// WinboxFileTransferTests.cs — router-free tests for the file download and upload of WinBox native (the mproxy handler
// [2,2]) and for the rename of a /file row on RouterOS 7.21+.
//
// Measured on 7.25.3, 7.21.5 and 6.49.21 (2026-12-30): the last write of an upload carries the bool 4, and without it
// RouterOS 7 leaves the file as <name>.tmp; a read past the end is refused; a new name sent to [72] is answered with success
// and changes nothing on 7.21+, where [72,5] takes it.

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects.TikSystem;
using tik4net.Winbox;
using tik4net.WinboxNative;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxFileTransferTests
    {
        private const string Mproxy = "[2,2]";
        private const int Handle = 7;
        private const int ChunkSize = 0x8000;

        private const string FilesWindow =
            "[{name:'Files',title:'Files',c:[" +
            "{name:'File',title:'File',type:'map',path:[ 72 ],nameval:'File Name',c:[" +
              "{name:'File Name',title:'Name',type:'string',id:'s1',width:200}," +
              "{name:'Type',type:'string',id:'s7',ro:1,width:100}]}]}]";

        // The router's side of [2,2]: one file, read in the chunk size asked for, written until the last chunk.
        private sealed class FileRouter
        {
            internal byte[]? Content;
            internal int? FailWriteNumber;
            internal bool TruncatedRead;
            internal readonly List<byte> Written = new List<byte>();
            private int _read;
            private int _writes;

            internal byte[] Answer(byte[] request)
            {
                var fields = M2Message.ParseAllFields(request);
                switch (NativeConnectionHarness.CommandOf(request))
                {
                    case WinboxM2Protocol.Mproxy.OpenRead when Content == null:
                        return Error(request, 0xFE0006, "cannot open source file");
                    case WinboxM2Protocol.Mproxy.OpenRead:
                        return NativeConnectionHarness.ReplyTo(request, M2Message.SessionIdField(Handle), M2Message.U32User(2, Content!.Length));
                    case WinboxM2Protocol.Mproxy.OpenWrite:
                        return NativeConnectionHarness.ReplyTo(request, M2Message.SessionIdField(Handle));
                    case WinboxM2Protocol.Mproxy.Read:
                        var chunk = TruncatedRead ? new byte[0] : Content!.Skip(_read).Take(Convert.ToInt32(fields[2].Value)).ToArray();
                        _read += chunk.Length;
                        return NativeConnectionHarness.ReplyTo(request, M2Message.RawUser(3, chunk));
                    case WinboxM2Protocol.Mproxy.Write when ++_writes == FailWriteNumber:
                        return Error(request, 0xFE0005, "cannot write");
                    case WinboxM2Protocol.Mproxy.Write:
                        Written.AddRange(WinboxMproxyClient.ExtractChunk(request) ?? new byte[0]);
                        return NativeConnectionHarness.ReplyTo(request);
                    default:
                        return NativeConnectionHarness.ReplyTo(request);
                }
            }

            private static byte[] Error(byte[] request, int code, string text)
                => NativeConnectionHarness.ReplyTo(request, M2Message.U32Sys(WinboxM2Protocol.SysKey.ErrorCode, code),
                    M2Message.StringSys(WinboxM2Protocol.SysKey.ErrorString, text));
        }

        private static byte[] Bytes(int length) => Enumerable.Range(0, length).Select(i => (byte)(i * 31 + i / 256)).ToArray();

        [DataTestMethod]
        [DataRow(0, 0)]
        [DataRow(10, 1)]
        [DataRow(ChunkSize, 1, DisplayName = "exactly one chunk: no read past the end")]
        [DataRow(3 * ChunkSize + 1, 4)]
        public void ADownloadReadsTheFileWhole(int length, int reads)
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                h.Answer = new FileRouter { Content = Bytes(length) }.Answer;

                CollectionAssert.AreEqual(Bytes(length), h.Connection.DownloadFile("flash/a.backup"));

                var open = h.RequestsWithCommand(WinboxM2Protocol.Mproxy.OpenRead).Single();
                Assert.AreEqual(Mproxy, Convert.ToString(open[WinboxM2Protocol.SysKey.To].Value));
                Assert.AreEqual("flash/a.backup", open[1].Value);
                Assert.AreEqual(reads, h.RequestsWithCommand(WinboxM2Protocol.Mproxy.Read).Count);
            }
        }

        [TestMethod]
        public void ADownloadThatEndsEarly_Throws()
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                h.Answer = new FileRouter { Content = Bytes(100), TruncatedRead = true }.Answer;
                var ex = Assert.ThrowsException<TikCommandTrapException>(() => h.Connection.DownloadFile("a.txt"));
                StringAssert.Contains(ex.Message, "0 of 100 bytes");
            }
        }

        [TestMethod]
        public void AMissingFile_IsNoSuchItem()
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                h.Answer = new FileRouter().Answer;
                Assert.ThrowsException<TikNoSuchItemException>(() => h.Connection.DownloadFile("missing.txt"));
            }
        }

        [DataTestMethod]
        [DataRow(0, 1, DisplayName = "an empty file is one empty last chunk")]
        [DataRow(10, 1)]
        [DataRow(ChunkSize, 1)]
        [DataRow(2 * ChunkSize + 1, 3)]
        [DataRow(70000, 3, DisplayName = "over the script limit")]
        public void AnUpload_MarksItsLastChunkOnly(int length, int writes)
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                var router = new FileRouter();
                h.Answer = router.Answer;

                h.Connection.UploadFile("a.bin", Bytes(length));

                CollectionAssert.AreEqual(Bytes(length), router.Written.ToArray());
                Assert.AreEqual("a.bin", h.RequestsWithCommand(WinboxM2Protocol.Mproxy.OpenWrite).Single()[1].Value);
                var sent = h.RequestsWithCommand(WinboxM2Protocol.Mproxy.Write);
                Assert.AreEqual(writes, sent.Count);
                CollectionAssert.AreEqual(Enumerable.Range(1, writes).Select(i => i == writes).ToArray(),
                    sent.Select(w => w.ContainsKey(WinboxM2Protocol.Mproxy.Key.LastChunk)).ToArray());
                Assert.AreEqual(0, h.RequestsWithCommand(WinboxM2Protocol.Mproxy.Cancel).Count);
            }
        }

        [TestMethod]
        public void AnUploadTheRouterRefuses_IsGivenUpOnTheRouter()
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                h.Answer = new FileRouter { FailWriteNumber = 2 }.Answer;

                var ex = Assert.ThrowsException<TikCommandTrapException>(() => h.Connection.UploadFile("a.bin", Bytes(3 * ChunkSize)));

                StringAssert.Contains(ex.Message, "cannot write");
                var cancel = h.RequestsWithCommand(WinboxM2Protocol.Mproxy.Cancel).Single();
                Assert.AreEqual((long)Handle, Convert.ToInt64(cancel[WinboxM2Protocol.RecordKey.Id].Value));
            }
        }

        [TestMethod]
        public void ARenameOnRouterOs6_IsRefused_AsTheApiRefusesIt()
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                typeof(WinboxNativeConnection).GetField("_routerVersion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(h.Connection, WinboxNativeConnection.ParseRouterVersion("6.49.21"));
                var ex = Assert.ThrowsException<TikCommandTrapException>(() => h.Connection.CreateCommandAndParameters(
                    "/file/set", TikSpecialProperties.Id, "*8020015", "name", "new.txt").ExecuteNonQuery());
                StringAssert.Contains(ex.Message, "unknown parameter");
                Assert.AreEqual(0, h.RequestsWithCommand(WinboxM2Protocol.Command.Set).Count);
            }
        }

        [DataTestMethod]
        [DataRow("7.25.3", true)]
        [DataRow("7.21.5", true)]
        [DataRow("7.20.8", false)]
        public void ARename_GoesToTheWindowThatTakesIt(string version, bool byName)
        {
            using (var h = new NativeConnectionHarness(FilesWindow))
            {
                typeof(WinboxNativeConnection).GetField("_routerVersion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(h.Connection, WinboxNativeConnection.ParseRouterVersion(version));
                byte[][] row =
                {
                    M2Message.U32Sys(WinboxM2Protocol.RecordKey.Id, 0x8020015), M2Message.StringSys(0x1, "old.txt"),
                    M2Message.StringSys(WinboxM2Protocol.RecordKey.RowName, "old.txt"),
                };
                h.Answer = req => NativeConnectionHarness.CommandOf(req) is WinboxM2Protocol.Command.GetAll or WinboxM2Protocol.Command.GetOne
                    ? NativeConnectionHarness.RecordsReply(req, row)
                    : NativeConnectionHarness.ReplyTo(req);

                h.Connection.CreateCommandAndParameters("/file/set", TikSpecialProperties.Id, "*8020015", "name", "new.txt").ExecuteNonQuery();

                var set = h.RequestsWithCommand(WinboxM2Protocol.Command.Set).Single();
                Assert.AreEqual(byName ? "[72,5]" : "[72]", Convert.ToString(set[WinboxM2Protocol.SysKey.To].Value));
                Assert.AreEqual("new.txt", set[1].Value);
                Assert.AreEqual(byName, set.ContainsKey(WinboxM2Protocol.RecordKey.NameId));
                Assert.AreEqual(!byName, set.ContainsKey(WinboxM2Protocol.RecordKey.Id));
            }
        }
    }
}
