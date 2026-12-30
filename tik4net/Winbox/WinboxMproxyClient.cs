using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Diagnostics;

namespace tik4net.Winbox
{
    /// <summary>
    /// The file transfer of the mproxy handler <c>[2,2]</c> over the native connection's M2 operations: the open and
    /// chunked read the catalog loads through (the plugin <c>list</c>, a <c>&lt;name&gt;.jg.gz</c>), and the download and
    /// upload of the user's files (<c>/file</c>).
    /// </summary>
    internal static class WinboxMproxyClient
    {
        // ── mproxy .jg fetch (gzip <name>.jg.gz over [2,2] cmd=7) ──────────────

        // `uniqueName` must be the version-stamped name from the mproxy "list" catalog
        // ("roteros-33a7039ff432.jg"), never the stable plugin name. The stable name is a trap: mproxy
        // *opens* "roteros.jg.gz" and even reports the right size, but the subsequent read never answers
        // and takes the whole M2 channel down with it, so every later plugin fails too.
        internal static string? FetchJg(WinboxNativeM2Operations ops, string uniqueName)
        {
            // The on-disk file in /home/web/webfig/ is "<unique>.gz" (gzip), served by the mproxy static
            // handler via cmd=7 (NOT cmd=3 = /var/pckg, which CHR denies). A refused open is harmless —
            // it is a clean error reply and the channel survives it.
            int handle = Open(ops, uniqueName + ".gz", WinboxM2Protocol.Mproxy.OpenStatic);
            if (handle < 0) handle = Open(ops, uniqueName, WinboxM2Protocol.Mproxy.OpenStatic);
            if (handle < 0) return null;

            byte[]? raw = Read(ops, handle);
            if (raw == null || raw.Length == 0) return null;

            // .jg.gz is gzip; a plain .jg is already text. Detect the gzip magic.
            if (raw.Length > 2 && raw[0] == 0x1F && raw[1] == 0x8B)
                raw = GzipDecompress(raw);
            return Encoding.UTF8.GetString(raw);
        }

        internal static int Open(WinboxNativeM2Operations ops, string filename, int openCmd)
        {
            byte[] msg = M2Message.BuildM2(
                M2Message.SysToArr(WinboxM2Protocol.Mproxy.Handler), M2Message.SysFrom(),
                M2Message.BoolSys(WinboxM2Protocol.SysKey.ReplyExpected, true), ops.NextReqIdField(),
                M2Message.U8Sys(WinboxM2Protocol.SysKey.Command, (byte)openCmd),  // OpenStatic(7) / OpenRead(3)
                M2Message.StringUser(WinboxM2Protocol.Mproxy.Key.FileName, filename));
            byte[] resp = ops.SendReceive(msg);
            try { return M2Message.ParseSessionId(resp); }
            catch { return -1; }
        }

        private const int MproxyChunk = WinboxM2Protocol.Mproxy.ChunkSize;

        internal static byte[]? Read(WinboxNativeM2Operations ops, int handle)
        {
            var all = new List<byte>();
            for (int guard = 0; guard < 256; guard++)
            {
                byte[] msg = M2Message.BuildM2(
                    M2Message.SysToArr(WinboxM2Protocol.Mproxy.Handler), M2Message.SysFrom(),
                    M2Message.BoolSys(WinboxM2Protocol.SysKey.ReplyExpected, true), ops.NextReqIdField(),
                    M2Message.SessionIdField(handle),
                    M2Message.U32User(WinboxM2Protocol.Mproxy.Key.MaxChunk, MproxyChunk),
                    M2Message.U8Sys(WinboxM2Protocol.SysKey.Command, WinboxM2Protocol.Mproxy.Read));  // read chunk
                byte[]? resp = ops.SendReceive(msg);
                byte[]? chunk = ExtractChunk(resp);
                if (chunk == null || chunk.Length == 0) break;
                all.AddRange(chunk);
                if (chunk.Length < MproxyChunk) break;
            }
            return all.Count > 0 ? all.ToArray() : null;
        }

        // ── The user's files (/file) ───────────────────────────────────────────

        /// <summary>The router's answer to opening a file that does not exist (error <c>0xFE0006</c>).</summary>
        internal const string NoSuchFileText = "cannot open source file";

        /// <summary>Reads the file <paramref name="name"/> whole.</summary>
        /// <exception cref="WinboxM2OperationException">The router refused the open or a read.</exception>
        internal static async Task<byte[]> DownloadAsync(WinboxNativeM2Operations ops, string name, CancellationToken cancellationToken)
        {
            byte[] opened = await SendAsync(ops, "file open", WinboxM2Protocol.Mproxy.OpenRead, cancellationToken,
                M2Message.StringUser(WinboxM2Protocol.Mproxy.Key.FileName, name)).ConfigureAwait(false);
            int handle = M2Message.ParseSessionId(opened);
            long size = M2Message.ParseAllFields(opened).TryGetValue(WinboxM2Protocol.Mproxy.Key.MaxChunk, out var s) && s.Value != null
                ? Convert.ToInt64(s.Value, CultureInfo.InvariantCulture)
                : throw new WinboxM2OperationException(0, "the reply carries no file size", "file open", WinboxM2Protocol.Mproxy.Handler);

            using (var content = new MemoryStream())
            {
                // Never past the size: a read at the end of the file is refused, not empty.
                while (content.Length < size)
                {
                    byte[] reply = await SendAsync(ops, "file read", WinboxM2Protocol.Mproxy.Read, cancellationToken,
                        M2Message.SessionIdField(handle),
                        M2Message.U32User(WinboxM2Protocol.Mproxy.Key.MaxChunk, MproxyChunk)).ConfigureAwait(false);
                    byte[]? chunk = ExtractChunk(reply);
                    if (chunk == null || chunk.Length == 0)
                        throw new WinboxM2OperationException(0, "the file ended after " + content.Length + " of " + size + " bytes",
                            "file read", WinboxM2Protocol.Mproxy.Handler);
                    content.Write(chunk, 0, chunk.Length);
                }
                return content.ToArray();
            }
        }

        /// <summary>
        /// Writes <paramref name="content"/> to the file <paramref name="name"/>, replacing an existing one. An upload that
        /// fails or is cancelled is given up on the router as well, so it leaves no <c>.tmp</c> file.
        /// </summary>
        /// <exception cref="WinboxM2OperationException">The router refused the open or a write.</exception>
        internal static async Task UploadAsync(WinboxNativeM2Operations ops, string name, byte[] content, CancellationToken cancellationToken)
        {
            byte[] opened = await SendAsync(ops, "file create", WinboxM2Protocol.Mproxy.OpenWrite, cancellationToken,
                M2Message.StringUser(WinboxM2Protocol.Mproxy.Key.FileName, name)).ConfigureAwait(false);
            int handle = M2Message.ParseSessionId(opened);
            try
            {
                int offset = 0;
                bool last;
                do   // an empty file is one empty last chunk
                {
                    var chunk = new byte[Math.Min(MproxyChunk, content.Length - offset)];
                    Buffer.BlockCopy(content, offset, chunk, 0, chunk.Length);
                    offset += chunk.Length;
                    last = offset == content.Length;
                    var fields = new List<byte[]>
                    {
                        M2Message.SessionIdField(handle),
                        M2Message.RawUser(WinboxM2Protocol.Mproxy.Key.Data, chunk),
                    };
                    if (last)
                        fields.Add(M2Message.BoolSys(WinboxM2Protocol.Mproxy.Key.LastChunk, true));
                    await SendAsync(ops, "file write", WinboxM2Protocol.Mproxy.Write, cancellationToken, fields.ToArray()).ConfigureAwait(false);
                }
                while (!last);
            }
            catch
            {
                try
                {
                    await SendAsync(ops, "file cancel", WinboxM2Protocol.Mproxy.Cancel, CancellationToken.None,
                        M2Message.SessionIdField(handle)).ConfigureAwait(false);
                }
                catch (Exception) { /* the upload's own failure is the one to report */ }
                throw;
            }
        }

        private static async Task<byte[]> SendAsync(WinboxNativeM2Operations ops, string operation, int command,
            CancellationToken cancellationToken, params byte[][] fields)
        {
            byte[] reply = await ops.SendReceiveAsync(
                M2Message.Request(WinboxM2Protocol.Mproxy.Handler, command, ops.NextReqIdField(), fields), cancellationToken).ConfigureAwait(false);
            WinboxNativeM2Operations.ThrowOnStatus(reply, operation, WinboxM2Protocol.Mproxy.Handler);
            return reply;
        }

        // Pull the raw/string file-content field (user namespace) out of a read response: the first non-empty one the
        // one TLV walk (M2Message.Walk) finds whole. An empty or cut-off field is stepped over by the walk's own rule —
        // a hand-written walk here once skipped an empty field from past its length and read the next field's first
        // byte as a length.
        internal static byte[]? ExtractChunk(byte[]? resp)
        {
            if (resp == null || resp.Length < 2 || resp[0] != 'M' || resp[1] != '2') return resp;
            foreach (var f in M2Message.Walk(resp))
            {
                M2Type? type = M2Types.FromTypeByte(f.Type);
                if ((f.Key >> 16) != 0 || (type != M2Type.String && type != M2Type.Raw))
                    continue;
                // The value follows its length: one byte for the short form, four for the long, two otherwise.
                int lenWidth = (f.Type & M2Message.TypeByte.Short) != 0 ? 1 : (f.Type & M2Message.TypeByte.Long) != 0 ? 4 : 2;
                int start = f.ValueStart + lenWidth;
                if (f.End > resp.Length || f.End <= start) continue;   // cut off, or empty
                return resp.Skip(start).Take(f.End - start).ToArray();
            }
            return null;
        }

        private static byte[] GzipDecompress(byte[] compressed)
        {
            using (var ms = new MemoryStream(compressed))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                gz.CopyTo(outMs);
                return outMs.ToArray();
            }
        }
    }
}
