using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    /// <summary>
    /// <c>DownloadFile</c> / <c>UploadFile</c>: WinBox native's own transfer on RouterOS 6 and 7, a script on RouterOS 7 over
    /// every other transport. And the rename of a file, which 7.21+ takes in another native window than the rest of the row.
    /// </summary>
    [TestClass]
    [TestLock("/file")]
    [TestCategory(TestCategories.AnyRouter)]
    public class FileTransferTest : TestBase
    {
        private string _prefix;
        private bool _writes;   // a skipped test leaves nothing, and a RouterOS 6 console lists /file slowly

        private bool IsNative => Connection is ITikWinboxNativeConnection;

        [TestInitialize]
        public void NamePrefix() => _prefix = "t4n-file-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        [TestCleanup]
        public void RemoveFiles()
        {
            if (!_writes)
                return;
            // The router lists a file a moment after it was written, so an empty list counts only when it stays empty.
            for (int empty = 0; empty < 3; empty++)
            {
                // A directory goes with its content, so one row a round.
                var file = Files().FirstOrDefault();
                if (file != null)
                {
                    try { Connection.Delete(file); }
                    catch (TikNoSuchItemException) { /* the router still listed it */ }
                    empty = -1;
                    continue;
                }
                System.Threading.Thread.Sleep(500);
            }
        }

        private System.Collections.Generic.List<File> Files()
            => Connection.LoadAll<File>().Where(f => f.Name.Value?.StartsWith(_prefix, StringComparison.Ordinal) == true).ToList();

        // A router lists a file a moment after it was written.
        private File Listed(string suffix)
        {
            for (int i = 0; ; i++)
            {
                var file = Files().SingleOrDefault(f => f.Name.Value == _prefix + suffix);
                if (file != null)
                    return file;
                Assert.IsTrue(i < 30, _prefix + suffix + " is not listed");
                System.Threading.Thread.Sleep(100);
            }
        }

        // Every byte value, and no period that a lost or repeated chunk could hide in.
        private static byte[] Bytes(int length) => Enumerable.Range(0, length).Select(i => (byte)(i * 31 + i / 251 + i / 24576)).ToArray();

        private void EnsureTransfers()
        {
            if (!IsNative)
                EnsureMinRouterOsVersion(7, "/execute as-string");
            _writes = true;
        }

        private void AssertRoundTrip(string name, byte[] content)
        {
            Connection.UploadFile(name, content);
            CollectionAssert.AreEqual(content, Connection.DownloadFile(name), name + ", " + content.Length + " bytes");
        }

        [TestMethod]
        public void AFileComesBackByteForByte()
        {
            EnsureTransfers();
            // 24576 is the script's chunk, 32768 native's.
            int[] sizes = IsNative ? new[] { 0, 1, 32768, 200001 } : new[] { 0, 1, 24576, 60000 };
            foreach (int size in sizes)
                AssertRoundTrip(_prefix + "-" + size + ".bin", Bytes(size));

            Listed("-" + sizes.Last() + ".bin");
            CollectionAssert.AreEquivalent(sizes.Select(s => _prefix + "-" + s + ".bin").ToArray(),
                Files().Select(f => f.Name.Value).ToArray(), "an upload must leave the file under its own name and nothing else");
        }

        [TestMethod]
        public void AnUploadReplacesTheFile()
        {
            EnsureTransfers();
            AssertRoundTrip(_prefix + ".bin", Bytes(700));
            AssertRoundTrip(_prefix + ".bin", Bytes(20));
            AssertRoundTrip(_prefix + ".bin", new byte[0]);
            Listed(".bin");
            Assert.AreEqual(1, Files().Count);
        }

        [TestMethod]
        public void ANameWithScriptCharacters()
        {
            EnsureTransfers();
            AssertRoundTrip(_prefix + " $x [y].txt", Bytes(40));
        }

        [TestMethod]
        public void TheTikLinkVerbsAndTheAsyncTwins()
        {
            EnsureTransfers();
            Connection.Link.File.Upload(_prefix + ".bin", Bytes(300));
            CollectionAssert.AreEqual(Bytes(300), Connection.Link.File.DownloadAsync(_prefix + ".bin").GetAwaiter().GetResult());
            Connection.UploadFileAsync(_prefix + ".bin", Bytes(10)).GetAwaiter().GetResult();
            CollectionAssert.AreEqual(Bytes(10), Connection.Link.File.Download(_prefix + ".bin"));
        }

        [TestMethod]
        public void ABackupIsDownloadedRightAfterItIsSaved()
        {
            EnsureTransfers();
            Connection.SaveBackup(_prefix);
            byte[] backup = Connection.DownloadFile(_prefix + ".backup");

            Assert.AreEqual(Listed(".backup").Size.Value, backup.Length);
            // The magic of an unencrypted backup.
            CollectionAssert.AreEqual(new byte[] { 0x88, 0xAC, 0xA1, 0xB1 }, backup.Take(4).ToArray());
        }

        [TestMethod]
        public void AMissingFileIsNoSuchItem()
        {
            EnsureTransfers();
            Assert.ThrowsException<TikNoSuchItemException>(() => Connection.DownloadFile(_prefix + "-missing.txt"));
        }

        [TestMethod]
        public void OnRouterOs6AScriptTransportSaysWhatToUse()
        {
            EnsureMaxRouterOsVersion(7, "a router with no /execute as-string");
            if (IsNative)
                Assert.Inconclusive("WinBox native transfers files on RouterOS 6.");
            var ex = Assert.ThrowsException<TikCommandTrapException>(() => Connection.DownloadFile("any.txt"));
            StringAssert.Contains(ex.Message, "needs RouterOS 7");
        }

        [TestMethod]
        public void AFileIsDeletedByName()
        {
            EnsureTransfers();
            string name = _prefix + " $x [y].txt";
            Connection.UploadFile(name, Bytes(5));
            Connection.DeleteFile(name);
            Assert.ThrowsException<TikNoSuchItemException>(() => Connection.DownloadFile(name));
            Assert.ThrowsException<TikNoSuchItemException>(() => Connection.DeleteFile(name));
        }

        [TestMethod]
        public void DirectoriesAreCreatedRenamedAndDeleted()
        {
            EnsureMinRouterOsVersion(7, "/file/add");
            _writes = true;
            Connection.CreateDirectory(_prefix + "/a/b");
            Assert.ThrowsException<TikAlreadyHaveSuchItemException>(() => Connection.CreateDirectory(_prefix + "/a"));
            Connection.UploadFile(_prefix + "/a/b/x.txt", Bytes(9));
            Connection.UploadFile(_prefix + "/new/n.txt", Bytes(2));   // creates the directory
            Listed("/new/n.txt");
            Connection.UploadFile(_prefix + "/y.txt", Bytes(1));

            Assert.ThrowsException<TikNoSuchItemException>(() => Connection.DeleteFile(_prefix + "/a"));
            Assert.ThrowsException<TikNoSuchItemException>(() => Connection.DeleteDirectory(_prefix + "/y.txt"));
            Assert.ThrowsException<TikAlreadyHaveSuchItemException>(() => Connection.RenameFile(_prefix + "/y.txt", _prefix + "/a/b/x.txt"));

            Connection.RenameFile(_prefix + "/y.txt", _prefix + "/a/z.txt");
            CollectionAssert.AreEqual(Bytes(1), Connection.DownloadFile(_prefix + "/a/z.txt"));
            Connection.Link.File.Rename(_prefix + "/a", _prefix + "/c");
            CollectionAssert.AreEqual(Bytes(9), Connection.DownloadFile(_prefix + "/c/b/x.txt"));

            Connection.DeleteDirectory(_prefix);
            for (int i = 0; i < 30 && Files().Count > 0; i++)
                System.Threading.Thread.Sleep(100);
            Assert.AreEqual(0, Files().Count, "a directory goes with its content");
            Assert.ThrowsException<TikNoSuchItemException>(() => Connection.DownloadFile(_prefix + "/c/b/x.txt"));
        }

        [TestMethod]
        public void OnRouterOs6ADirectoryOrARenameIsRefused()
        {
            EnsureMaxRouterOsVersion(7, "a router that cannot create a directory");
            _writes = true;
            Assert.ThrowsException<TikNoSuchCommandException>(() => Connection.CreateDirectory(_prefix));
            Connection.SaveBackup(_prefix);
            // The console says "expected end of command", which is a class of its own under the trap.
            try
            {
                Connection.RenameFile(_prefix + ".backup", _prefix + "-b.backup");
                Assert.Fail("RouterOS 6 cannot rename a file");
            }
            catch (TikCommandTrapException ex) { Assert.IsNotInstanceOfType(ex, typeof(TikNoSuchItemException)); }
            Connection.DeleteFile(_prefix + ".backup");
        }

        [TestMethod]
        public void ARenameTakesEffect()
        {
            EnsureTransfers();
            Connection.UploadFile(_prefix + "-old.txt", Bytes(30));
            var file = Listed("-old.txt");
            file.Name = _prefix + "-new.txt";
            if (GetMikrotikVersion().Major < 7)
            {
                Assert.ThrowsException<TikCommandTrapException>(() => Connection.Save(file));
                return;
            }
            Connection.Save(file);

            Listed("-new.txt");
            Assert.AreEqual(1, Files().Count, "the old name must be gone");
            CollectionAssert.AreEqual(Bytes(30), Connection.DownloadFile(_prefix + "-new.txt"));
        }
    }
}
