using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    /// <summary>
    /// <c>/system/backup/save</c>: the file appears in <c>/file</c> as <c>&lt;name&gt;.backup</c>, with and without a
    /// password. On WinBox native it is the Files window's Backup doit.
    /// </summary>
    /// <remarks>Holds <c>/file</c>: a backup being written reads <c>type=backup</c> and <c>.backup file</c> once it is
    /// done, so a test comparing the file list between two reads must not overlap it.</remarks>
    [TestClass]
    [TestLock("/file")]
    public class SystemBackupSaveTest : TestBase
    {
        [TestMethod]
        public void SaveBackupWritesTheNamedFile()
        {
            string name = "t4n-bk-" + Guid.NewGuid().ToString("N").Substring(0, 10);
            try
            {
                Connection.SaveBackup(name);
                Connection.Link.System.Backup.Save.Execute(name + "-pw", "t4n-pass");
                Connection.SaveBackupAsync(name + "-async").GetAwaiter().GetResult();

                var saved = Backups(name).Select(f => f.Name.Value).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                CollectionAssert.AreEqual(new[] { name + "-async.backup", name + "-pw.backup", name + ".backup" }, saved);
            }
            finally
            {
                foreach (var file in Backups(name))
                    Connection.Delete(file);
            }
        }

        private System.Collections.Generic.List<File> Backups(string name)
            => Connection.LoadAll<File>().Where(f => f.Name.Value?.StartsWith(name, StringComparison.Ordinal) == true).ToList();
    }
}
