// WinboxDiskAndBgpAsTests.cs — router-free tests for three menus whose rows the lab first had on 2026-12-31.
//
// Every value is from 7.25.3: the row was written over the API, then read over the API and natively side by side.
//   * a BGP instance's as=65030/65005 (AS and confederation sub-AS) and a connection's remote.as=65010/65003;
//   * /ip/tftp reading-window-size, a key the window does not draw;
//   * /disk: a RAM disk, a partition of it, a formatted and shared one, and a RAID 1 with one member.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxDiskAndBgpAsTests
    {
        private static WinboxFieldResolver Resolver(string apiPath, int[] handler, string window, out WinboxJgCatalog catalog)
        {
            catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto("[{name:'M',title:'M',group:'M',c:[" + window + "]}]"), "the trimmed window must parse");
            return new WinboxFieldResolver(apiPath, handler, catalog, new Dictionary<string, int>(), routerVersion: new System.Version(7, 25, 3));
        }

        private static Dictionary<string, string> Decode(string apiPath, int[] handler, string window,
            params (int key, M2Type wire, object value)[] fields)
        {
            var resolver = Resolver(apiPath, handler, window, out var catalog);
            var rec = fields.ToM2Record(f => f.key, f => new M2Value(f.wire, f.value));
            return new WinboxRecordCodec(null, catalog).DecodeRecord(rec, resolver.DecodePlan());
        }

        // The u32 fields an encoded write carries, by key.
        private static Dictionary<int, uint> Written(IEnumerable<byte[]> fields)
            => M2Message.ParseAllFields(M2Message.BuildM2(fields.ToArray()))
                .Where(f => f.Value.Type == M2Type.U32)
                .ToDictionary(f => f.Key, f => System.Convert.ToUInt32(f.Value.Value));

        // ── BGP: AS and sub-AS ───────────────────────────────────────────────

        private static readonly int[] BgpInstance = { 44, 48 };
        private static readonly int[] BgpConnection = { 44, 34 };

        private const string AsOption =
            "{name:'AS',type:'opt',width:100,c:[{type:'tuple',separate:1,c:[{name:'AS',type:'opt',c:[{type:'as',id:'u2c3005'}]}," +
            "{name:'Sub AS',type:'opt',opt:1,c:[{type:'as',id:'u2c3006'}]}]}]}";

        private const string InstanceWindow =
            "{name:'BGP Instance',title:'Instances',type:'map',path:[ 44,48 ],c:[{name:'Name',type:'string',id:'sfe0010'}," + AsOption + "]}";

        private const string ConnectionWindow =
            "{name:'Connection',title:'Connections',type:'map',path:[ 44,34 ],c:[{name:'Name',type:'string',id:'sfe0010'}," + AsOption + "," +
            "{name:'Remote AS',type:'opt',width:60,c:[{type:'tuple',separate:1,c:[{name:'AS',type:'opt',c:[{type:'as',id:'u2c2011'}]}," +
            "{name:'Sub AS',type:'opt',opt:1,c:[{type:'as',id:'u2c2012'}]}]}]}]}";

        [TestMethod]
        public void ABgpInstancesSubAs_IsPartOfItsAs()
        {
            var row = Decode("/routing/bgp/instance", BgpInstance, InstanceWindow,
                (0x2C3005, M2Type.U32, 65030u), (0x2C3006, M2Type.U32, 65005u));

            Assert.AreEqual("65030/65005", row["as"]);
            Assert.IsFalse(row.ContainsKey("sub-as"), "the API has no sub-as");
        }

        [TestMethod]
        public void ABgpInstanceWithNoSubAs_ReadsItsAsAlone()
        {
            var row = Decode("/routing/bgp/instance", BgpInstance, InstanceWindow, (0x2C3005, M2Type.U32, 65001u));

            Assert.AreEqual("65001", row["as"]);
        }

        [TestMethod]
        public void ABgpConnectionsRemoteSubAs_IsPartOfItsRemoteAs()
        {
            var row = Decode("/routing/bgp/connection", BgpConnection, ConnectionWindow,
                (0x2C2011, M2Type.U32, 65010u), (0x2C2012, M2Type.U32, 65003u));

            Assert.AreEqual("65010/65003", row["remote.as"]);
        }

        [TestMethod]
        public void ABgpConnectionsOwnAs_LeavesOutTheSubAsOfItsInstance()
        {
            // The API prints as=65031 on this connection, its instance being 65031/65005.
            var row = Decode("/routing/bgp/connection", BgpConnection, ConnectionWindow,
                (0x2C3006, M2Type.U32, 65005u), (0x2C3005, M2Type.U32, 65031u));

            Assert.AreEqual("65031", row["as"]);
            Assert.IsFalse(row.ContainsKey("sub-as"));
        }

        [DataTestMethod]
        [DataRow("/routing/bgp/instance", "as", 0x2C3005, 0x2C3006)]
        [DataRow("/routing/bgp/connection", "remote.as", 0x2C2011, 0x2C2012)]
        public void AnAsWithASubAs_IsWrittenToBothKeys(string path, string field, int asKey, int subKey)
        {
            bool instance = path.EndsWith("instance");
            var resolver = Resolver(path, instance ? BgpInstance : BgpConnection, instance ? InstanceWindow : ConnectionWindow, out _);

            var both = Written(resolver.EncodeField(field, "65010/65003"));
            var alone = Written(resolver.EncodeField(field, "65010"));

            Assert.AreEqual(65010u, both[asKey]);
            Assert.AreEqual(65003u, both[subKey]);
            Assert.AreEqual(65010u, alone[asKey]);
            Assert.IsFalse(alone.ContainsKey(subKey));
        }

        [TestMethod]
        public void SettingAnAsAlone_ClearsTheSubAsTheRowHad()
        {
            // The API's set as=65030 drops the sub-AS; a write of the first key alone leaves it on the row.
            var resolver = Resolver("/routing/bgp/instance", BgpInstance, InstanceWindow, out _);

            CollectionAssert.AreEqual(new[] { (1 << 27) | 0x2C3006 }, resolver.PartsLeftOut("as", "65030").ToArray());
            Assert.AreEqual(0, resolver.PartsLeftOut("as", "65030/65005").Count);
            Assert.AreEqual(0, resolver.PartsLeftOut("name", "x").Count);
        }

        [TestMethod]
        public void UnsettingAnAs_NamesBothKeys()
        {
            var ids = new List<int>();
            Resolver("/routing/bgp/instance", BgpInstance, InstanceWindow, out _).EncodeUnsetField("as", ids);

            CollectionAssert.AreEquivalent(new[] { (1 << 27) | 0x2C3005, (1 << 27) | 0x2C3006 }, ids);
        }

        // ── /ip/tftp ─────────────────────────────────────────────────────────

        private const string TftpWindow =
            "{name:'TFTP',title:'TFTP Rules',type:'map',path:[ 64,1 ],c:[{name:'Req. Filename',type:'string',id:'s2'}]}";

        [DataTestMethod]
        [DataRow(0u, "none")]
        [DataRow(0xFFFFFFFFu, "pipelining")]
        public void TheTftpReadingWindow_IsReadAndWrittenAsItsWord(uint wire, string word)
        {
            var row = Decode("/ip/tftp", new[] { 64, 1 }, TftpWindow, (0xE, M2Type.U32, wire));
            Assert.AreEqual(word, row["reading-window-size"]);

            var resolver = Resolver("/ip/tftp", new[] { 64, 1 }, TftpWindow, out _);
            Assert.AreEqual(wire, Written(resolver.EncodeField("reading-window-size", word))[0xE]);
        }

        // ── /disk ────────────────────────────────────────────────────────────

        private static readonly int[] DiskHandler = { 79, 1 };

        // The 7.25.3 'Disks' window, cut to the fields the tests carry.
        private const string DiskWindow =
            "{name:'Disk',title:'Disks',type:'map',path:[ 79,1 ],nameval:'Slot',c:[" +
            "{name:'Parent ID',type:'number',id:'u19',def:4294967295,nonpublic:1},{name:'Slot',type:'string',id:'s16'}," +
            "{name:'Default Slot',type:'string',id:'s18',ro:1}," +
            "{name:'Type',type:'enm',id:'u1d',def:6,values:{type:'static',map:{0:'raid',5:'partition',6:'tmpfs',7:'ramdisk',4294967295:'hardware'}}}," +
            "{name:'State',type:'string',id:'s65',ro:1}," +
            "{type:'deck',panes:[{vals:[0],c:[" +
              "{name:'RAID Type',type:'enm',id:'u20',values:{type:'static',map:{0:'0',1:'1',4:'4',5:'5',6:'6',4294967295:'linear'}}}," +
              "{name:'RAID Chunk Size',type:'enm',id:'u28',on:'raid_and_type',values:{type:'static',map:{512:'512K',1024:'1M'}}}," +
              "{name:'RAID Member State',type:'string',id:'s64',ro:1}]}],selon:'Type'}," +
            "{name:'NVMe TCP Export',type:'bool',id:'b32'},{name:'NVMe TCP Server Port',type:'number',id:'u33',on:'nvme_tcp_export'}," +
            "{name:'iSCSI Export',type:'bool',id:'b46'},{name:'iSCSI Server IQN',type:'string',id:'s4c',on:'iscsi_sharing'}," +
            "{name:'SMB Sharing',type:'bool',id:'b5a'},{name:'SMB Server User',type:'string',id:'s61',on:'smb_sharing'}," +
            "{name:'SMB Server Encryption',type:'bool',id:'b63',on:'smb_sharing'}," +
            "{name:'RAID Master',type:'enm',id:'u23',def:4294967295,values:{type:'defenum',defid:4294967295,defname:'none',values:{type:'dynamic',path:[ 79,1 ]}}}," +
            "{name:'RAID Role',type:'enm',id:'u22',on:'raid_and_master',values:{type:'static',map:{4294967295:'spare'}},c:[{type:'number'}]}," +
            "{name:'Parent',type:'enm',id:'u19',def:4294967295,on:'part',values:{type:'defenum',defid:4294967295,defname:'',values:{type:'dynamic',path:[ 79,1 ]}}}," +
            "{name:'Tmpfs Max Size',type:'bigunit',id:'q64',on:'tmpfs'}," +
            "{name:'Label',type:'string',id:'s1',ro:1},{name:'UUID',type:'string',id:'s9',ro:1}," +
            "{name:'FS',type:'enm',id:'u3',def:4294967295,ro:1,values:{type:'static',map:{0:'fat32',1:'ext4',4294967295:'-'}}}," +
            "{name:'Interface',type:'string',id:'s14',ro:1},{name:'Mount Point',type:'string',id:'s98',ro:1}," +
            "{name:'Size',type:'bigbytes',id:'q4',opt:1,ro:1},{name:'Active Time',type:'bigdecimal',id:'q3f1',opt:1,postfix:'ms',ro:1}," +
            "{name:'raid member',type:'flag',id:'b1f'}," +
            "{name:'part',type:'cond',hidedynamicly:1,c:[{on:'Type',pred:{type:'number',value:[5]}}]}," +
            "{name:'raid_and_type',type:'cond',hidedynamicly:1,c:[{on:'RAID Type',pred:{type:'number',value:[0,4,5,6]}}]}," +
            "{name:'raid_and_master',type:'cond',hidedynamicly:1,c:[{on:'RAID Master',pred:{type:'not',pred:{type:'number',value:[4294967295]}}}]}]}";

        private static Dictionary<string, string> Disk(params (int key, M2Type wire, object value)[] fields)
            => Decode("/disk", DiskHandler, DiskWindow, fields);

        private static void HasNone(Dictionary<string, string> row, params string[] names)
        {
            foreach (string name in names)
                Assert.IsFalse(row.ContainsKey(name), name + "=" + (row.TryGetValue(name, out var v) ? v : null));
        }

        [TestMethod]
        public void AnUnformattedRamDisk_ReadsAsTheApiPrintsIt()
        {
            var row = Disk((0x16, M2Type.String, "t4ngap"), (0x18, M2Type.String, ""), (0x1D, M2Type.U32, 7u), (0x19, M2Type.U32, 0xFFFFFFFFu),
                (0x3, M2Type.U32, 0xFFFFFFFFu), (0x1E, M2Type.U32, 512u), (0x4, M2Type.U64, 8388608UL), (0x3F1, M2Type.U64, 20UL),
                (0x32, M2Type.Bool, false), (0x33, M2Type.U32, 4420u), (0x46, M2Type.Bool, false), (0x4C, M2Type.String, "iqn.2000-02.com.mikrotik:t4ngap"),
                (0x5A, M2Type.Bool, false), (0x61, M2Type.String, "guest"), (0x63, M2Type.Bool, false), (0x23, M2Type.U32, 0xFFFFFFFFu),
                (0x22, M2Type.U32, 0xFFFFFFFFu), (0x1F, M2Type.Bool, false), (0x65, M2Type.String, ""), (0x64, M2Type.String, ""),
                (0x1, M2Type.String, ""), (0x9, M2Type.String, ""), (0x98, M2Type.String, ""), (0xFE000D, M2Type.Bool, false));

            Assert.AreEqual("", row["slot-default"]);
            Assert.AreEqual("", row["parent"]);
            Assert.AreEqual("512", row["sector-size"]);
            Assert.AreEqual("-", row["fs"]);
            Assert.AreEqual("20ms", row["active-time"]);
            Assert.AreEqual("none", row["raid-master"]);
            HasNone(row, "default-slot", "parent-id", "nvme-tcp-server-port", "iscsi-server-iqn", "smb-server-user", "smb-server-encryption",
                "raid-role", "raid-member-state", "state", "label", "fs-label", "uuid", "fs-uuid", "mount-point", "default");
        }

        [TestMethod]
        public void APartition_NamesNoSizeOfItsOwn()
        {
            var row = Disk((0x16, M2Type.String, "t4ngap-p1"), (0x1D, M2Type.U32, 5u), (0x19, M2Type.U32, 3u),
                (0x1E, M2Type.U32, 0u), (0x4, M2Type.U64, 0UL), (0x14, M2Type.String, ""));

            Assert.IsTrue(row.ContainsKey("parent"), "the partition's disk, by name once the table is read");
            HasNone(row, "parent-id", "sector-size", "size", "interface");
        }

        [TestMethod]
        public void AFormattedAndSharedDisk_ReadsItsFileSystemAndItsShare()
        {
            var row = Disk((0x1D, M2Type.U32, 7u), (0x3, M2Type.U32, 1u), (0x1, M2Type.String, "t4nlabel"), (0x9, M2Type.String, "92e8c042"),
                (0xC8, M2Type.U64, 4096UL), (0xC9, M2Type.U64, 4085UL), (0x98, M2Type.String, "t4ngap2"),
                (0x5A, M2Type.Bool, true), (0x61, M2Type.String, "guest"), (0x63, M2Type.Bool, false),
                (0x32, M2Type.Bool, true), (0x33, M2Type.U32, 4420u));

            Assert.AreEqual("ext4", row["fs"]);
            Assert.AreEqual("t4nlabel", row["fs-label"]);
            Assert.AreEqual("92e8c042", row["fs-uuid"]);
            Assert.AreEqual("4096", row["total-inodes"]);
            Assert.AreEqual("4085", row["free-inodes"]);
            Assert.AreEqual("t4ngap2", row["mount-point"]);
            Assert.AreEqual("guest", row["smb-server-user"]);
            Assert.AreEqual("false", row["smb-server-encryption"]);
            Assert.AreEqual("4420", row["nvme-tcp-server-port"]);
        }

        [TestMethod]
        public void ARaidMember_ReadsItsRoleAndState()
        {
            var row = Disk((0x1D, M2Type.U32, 7u), (0x23, M2Type.U32, 6u), (0x22, M2Type.U32, 0u), (0x1F, M2Type.Bool, true),
                (0x64, M2Type.String, "0:in_sync"));

            Assert.AreEqual("0", row["raid-role"]);
            Assert.AreEqual("0:in_sync", row["raid-member-state"]);
        }

        [TestMethod]
        public void ARaid_ReadsItsUuid_AndItsChunkSizeOnlyWhereTheLevelHasOne()
        {
            var mirror = Disk((0x1D, M2Type.U32, 0u), (0x20, M2Type.U32, 1u), (0x28, M2Type.U32, 1024u),
                (0x2A, M2Type.String, "04cbbdec-baab5216-8ad762b2-2b74d214"), (0x65, M2Type.String, "degraded by 1, clean"));
            var raid5 = Disk((0x1D, M2Type.U32, 0u), (0x20, M2Type.U32, 5u), (0x28, M2Type.U32, 1024u));

            Assert.AreEqual("04cbbdec-baab5216-8ad762b2-2b74d214", mirror["raid-uuid"]);
            Assert.AreEqual("degraded by 1, clean", mirror["state"]);
            HasNone(mirror, "raid-chunk-size");
            Assert.AreEqual("1M", raid5["raid-chunk-size"]);
        }

        [TestMethod]
        public void ATmpfsSize_SharesTheMemberStatesKey()
        {
            // The router sends both on one record, the member state empty.
            var fields = M2Message.ParseAllFields(M2Message.BuildM2(M2Message.U32Sys(0x1D, 6), M2Message.StringSys(0x64, ""),
                M2Message.U64Sys(0x64, 4194304)));
            var resolver = Resolver("/disk", DiskHandler, DiskWindow, out var catalog);
            var row = new WinboxRecordCodec(null, catalog).DecodeRecord(fields, resolver.DecodePlan());

            Assert.AreEqual("4194304", row["tmpfs-max-size"]);
            HasNone(row, "raid-member-state");
        }
    }
}
