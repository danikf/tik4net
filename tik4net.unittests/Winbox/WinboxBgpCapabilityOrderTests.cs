// WinboxBgpCapabilityOrderTests.cs — router-free tests for the order a BGP session's capability set reads in.
//
// The API prints /routing/bgp/session local.capabilities=mp,rr,enhe,gr,as4 (7.25.3, the lab's session to CHR2) where
// the window's bits run mp 1, rr 2, enhe 5, as4 30, gr 31, so native read 'mp,rr,enhe,as4,gr'. RouterOS prints the
// capabilities by their BGP capability code (RFC 5492 registry: gr 64, as4 65), and the window's bits are those codes:
// the same number up to role (9), 95 minus the code from gr (bit 31) down to fqdn (bit 22, code 73).

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    [TestClass]
    public class WinboxBgpCapabilityOrderTests
    {
        // The BGP Session window of 7.25.3, cut to its remote capabilities (the local ones share the map's shape).
        private const string SessionWindow =
            "[{name:'BGP Session',title:'Sessions',type:'map',path:[ 44,33 ],nameval:'Name',ro:1,c:[" +
            "{name:'Name',type:'string',id:'sfe0010'}," +
            "{name:'Remote Capabilities',type:'set',id:'u2c2117',values:{type:'static',map:{1:'mp',2:'rr',3:'orf',5:'enhe'," +
              "6:'em',7:'sec',8:'ml',9:'role',22:'fqdn',24:'llgr',25:'err',26:'ap',27:'ms',28:'dyn',30:'as4',31:'gr'}}}]}]";

        private static string Capabilities(params int[] bits)
        {
            var catalog = new WinboxJgCatalog();
            Assert.IsTrue(catalog.TryParseInto(SessionWindow), "the trimmed window must parse");
            var resolver = new WinboxFieldResolver("/routing/bgp/session", new[] { 44, 33 }, catalog, new Dictionary<string, int>());
            uint mask = 0;
            foreach (int bit in bits) mask |= 1u << bit;
            var rec = new M2Record { [0x2C2117] = new M2Value(M2Type.U32, mask) };
            var decoded = new WinboxRecordCodec(null, catalog).DecodeRecord(rec, resolver.BuildKeyToApiName(), resolver.BuildKeyToField());
            Assert.IsTrue(decoded.TryGetValue("remote.capabilities", out var value), "the field must decode under the API's name");
            return value;
        }

        [TestMethod]
        public void TheCapabilities_ReadInTheApisOrder()
        {
            Assert.AreEqual("mp,rr,enhe,gr,as4", Capabilities(1, 2, 5, 30, 31));
        }

        [TestMethod]
        public void TheCapabilities_RunByTheirBgpCode()
        {
            Assert.AreEqual("mp,role,gr,as4,dyn,ms,ap,err,llgr,fqdn", Capabilities(31, 30, 28, 27, 26, 25, 24, 22, 9, 1));
        }
    }
}
