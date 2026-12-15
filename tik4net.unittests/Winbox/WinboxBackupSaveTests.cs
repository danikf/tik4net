using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    /// <summary>
    /// <c>/system/backup/save</c> over WinBox native: the Files window's backup doit on handler <c>[67]</c>, cmd 1, with the
    /// caller's name and password as its <c>s1</c> / <c>s2</c> arguments.
    /// </summary>
    /// <remarks>
    /// The API's menu and verb name nothing in the catalog: the doit hangs in the Files group, titled <c>Backup Config</c>
    /// on 7.x and <c>Backup</c> on 6.49, beside <c>Restore</c> (cmd 2) on the same handler. Its argument labels are the
    /// API's names (<c>Name</c>, <c>Password</c>, <c>Encryption</c>, <c>Don't Encrypt</c>), so only the path and the verb
    /// need an alias (Docs/winbox-native-m2-protocol.md, <i>Backup save is the Files window's doit</i>).
    /// </remarks>
    [TestClass]
    public class WinboxBackupSaveTests
    {
        // roteros.jg of 7.25.3, the Files group cut down to its file list and the two doits on [67].
        private const string Files7 =
            "[{name:'Files',title:'Files',icon:2,c:[" +
            "{name:'File',title:'File',type:'map',path:[ 72 ],nameval:'File Name',nonaddable:1,removable:1,c:[{name:'File Name',type:'string',id:'s1'}]}," +
            "{title:'Backup Config',type:'doit',path:[ 67 ],cmd:1,hide:1,c:[{name:'Name',type:'string',id:'s1',opt:1}," +
            "{name:'Password',type:'secret',id:'s2',on:'encrypt',opt:1},{name:'Encryption',type:'enm',id:'u5',on:'encrypt'," +
            "values:{type:'static',map:[ 'aes-sha256','rc4' ]}},{name:'Don\\'t Encrypt',type:'bool',id:'b3'}," +
            "{name:'encrypt',type:'cond',c:[{on:'Don\\'t Encrypt',pred:{type:'bool',value:0}}]}]}," +
            "{title:'Restore',type:'doit',path:[ 67 ],cmd:2,hide:1,c:[{name:'Backup File',type:'string',id:'s1'},{name:'Password',type:'secret',id:'s2',opt:1}]}" +
            "]}]";

        // The same on 6.49.21: the doit is titled 'Backup'.
        private static readonly string Files6 = Files7.Replace("title:'Backup Config'", "title:'Backup'");

        private const int Save = 1;

        [DataTestMethod]
        [DataRow(false, DisplayName = "7.x catalog")]
        [DataRow(true, DisplayName = "6.49 catalog")]
        public void SaveSendsTheBackupDoitWithTheNameAndPassword(bool routerOs6)
        {
            using (var h = new NativeConnectionHarness(routerOs6 ? Files6 : Files7))
            {
                h.Connection.CreateCommandAndParameters("/system/backup/save", "name", "t4n-bk", "password", "secret")
                    .ExecuteNonQuery();

                var save = h.RequestsWithCommand(Save).Single();
                Assert.AreEqual("[67]", Convert.ToString(save[WinboxM2Protocol.SysKey.To].Value), "the backup handler");
                Assert.AreEqual("t4n-bk", save[0x1].Value);
                Assert.AreEqual("secret", save[0x2].Value);
                Assert.AreEqual(0, h.RequestsWithCommand(2).Count, "Restore must never be sent");
            }
        }

        [TestMethod]
        public void SaveWithNoArgumentsSendsTheDoitAlone()
        {
            using (var h = new NativeConnectionHarness(Files7))
            {
                h.Connection.CreateCommand("/system/backup/save").ExecuteNonQuery();

                var save = h.RequestsWithCommand(Save).Single();
                Assert.IsFalse(save.Keys.Any(k => (k & 0xFF0000) == 0), "no argument was given, so none may be sent");
            }
        }

        [TestMethod]
        public void LoadIsNotSave()
        {
            // 'load' restores and reboots; the alias names 'save' only, so it stays refused rather than reaching cmd 1.
            using (var h = new NativeConnectionHarness(Files7))
            {
                Assert.ThrowsException<NotSupportedException>(() =>
                    h.Connection.CreateCommandAndParameters("/system/backup/load", "name", "x").ExecuteNonQuery());
                Assert.AreEqual(0, h.Requests.Count(r => r.ContainsKey(WinboxM2Protocol.SysKey.Command)
                    && Convert.ToInt64(r[WinboxM2Protocol.SysKey.Command].Value) is 1 or 2));
            }
        }
    }
}
