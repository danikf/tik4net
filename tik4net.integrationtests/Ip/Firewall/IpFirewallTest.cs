using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;

namespace tik4net.integrationtests
{
    [TestClass]
    public class IpFirewallTest : TestBase
    {
        /// <summary>
        /// Every <c>action</c> the router accepts on <c>/ip/firewall/mangle</c> and
        /// <c>/ip/firewall/filter</c> must be readable back through the entity's enum.
        /// </summary>
        /// <remarks>
        /// <para>
        /// An action value the enum does not know is not a missing property — <c>TikEnumMetadata.Parse</c>
        /// throws <c>FormatException</c>, and that fails the <b>whole</b> <c>LoadAll</c>. So one unmapped
        /// action makes the entire menu unreadable for anyone whose router uses it, which is how
        /// <c>mark-routing</c> (shipped with an empty wire value since v1.2.0) and <c>fasttrack-connection</c>
        /// — a rule in the DEFAULT RouterOS firewall — went unnoticed: the lab router did not happen to have
        /// one, so nothing read them.
        /// </para>
        /// <para>
        /// The rows are created over the command API rather than the mapper, because <c>mark-routing</c> and
        /// <c>route</c> need companion fields (<c>new-routing-mark</c>, <c>route-dst</c>) the entity does not
        /// map — and the read path is what is being pinned regardless. They are created <b>disabled</b>: the
        /// suite runs over the very path a firewall rule governs.
        /// </para>
        /// </remarks>
        [TestMethod]
        public void EveryFirewallActionTheRouterAcceptsCanBeReadBack()
        {
            const string marker = "t4n-actionprobe";
            var created = new List<(string Path, string Id)>();

            // Residue from an earlier run that could not reach its own cleanup - a receive timeout kills the
            // connection the cleanup would have used - would otherwise be indistinguishable from this run's
            // rows. Swept first, and the assertions below match on .id rather than on the marker, so a leftover
            // cannot decide the result either way.
            SweepProbeRows("/ip/firewall/mangle", marker);
            SweepProbeRows("/ip/firewall/filter", marker);

            // An action this RouterOS does not have is not part of what "the router accepts": mangle's
            // action=drop is refused with a syntax error on 7.19.6 and accepted on 7.24.4 (measured on both,
            // raw over Telnet). Such an action is left out of the run rather than failing it.
            var expectedMangle = new List<FirewallMangle.ActionType>();
            var absent = new List<string>();

            try
            {
                if (AddRuleIfTheRouterHasTheAction("/ip/firewall/mangle", absent, created,
                        "chain", "prerouting", "action", "drop", "disabled", "yes", "comment", marker))
                    expectedMangle.Add(FirewallMangle.ActionType.Drop);
                if (AddRuleIfTheRouterHasTheAction("/ip/firewall/mangle", absent, created,
                        "chain", "prerouting", "action", "fasttrack-connection", "disabled", "yes", "comment", marker))
                    expectedMangle.Add(FirewallMangle.ActionType.FasttrackConnection);
                if (AddRuleIfTheRouterHasTheAction("/ip/firewall/mangle", absent, created,
                        "chain", "prerouting", "action", "mark-routing", "new-routing-mark", "main",
                        "disabled", "yes", "comment", marker))
                    expectedMangle.Add(FirewallMangle.ActionType.MarkRouting);
                if (AddRuleIfTheRouterHasTheAction("/ip/firewall/mangle", absent, created,
                        "chain", "prerouting", "action", "route", "route-dst", "192.0.2.1",
                        "disabled", "yes", "comment", marker))
                    expectedMangle.Add(FirewallMangle.ActionType.Route);
                bool filterFasttrack = AddRuleIfTheRouterHasTheAction("/ip/firewall/filter", absent, created,
                    "chain", "forward", "action", "fasttrack-connection", "connection-state", "established,related",
                    "disabled", "yes", "comment", marker);
                if (absent.Count > 0)
                    Console.WriteLine("actions this RouterOS does not have, left out: " + string.Join(", ", absent));

                // Filtered to this test's own rows rather than LoadAll. Reading the whole menu was the
                // stronger check, and it cost the test its reliability: on a router carrying a few thousand
                // rules RouterOS intermittently stops part-way through a print (MangleLoadStallProbe), so a
                // full read here goes red for a reason that has nothing to do with the enum. The stronger
                // check lives router-free in FirewallActionVocabularyTests, which compares the enums against
                // the vocabulary the router itself reports.
                var mine = new HashSet<string>(created.Select(c => c.Id));
                var mangle = Connection.LoadList<FirewallMangle>(
                    Connection.CreateParameter("comment", marker))
                    .Where(m => mine.Contains(m.Id)).ToList();
                var filter = Connection.LoadList<FirewallFilter>(
                    Connection.CreateParameter("comment", marker))
                    .Where(f => mine.Contains(f.Id)).ToList();

                CollectionAssert.AreEquivalent(expectedMangle, mangle.Select(m => m.Action.Value).ToList(),
                    "the probe rules must read back as the actions they were created with");

                Assert.IsTrue(!filterFasttrack || filter.Any(f => f.Action == FirewallFilter.ActionType.FasttrackConnection),
                    "the fasttrack-connection filter rule must read back as FasttrackConnection");
            }
            finally
            {
                foreach (var (path, id) in created)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    try
                    {
                        Connection.CreateCommandAndParameters(path + "/remove", TikSpecialProperties.Id, id)
                                  .ExecuteNonQuery();
                    }
                    catch (Exception ex) { Console.WriteLine($"cleanup of {path} {id} failed: {ex.Message}"); }
                }
            }
        }

        /// <summary>
        /// Adds one probe rule, and reports whether this RouterOS has the action at all: a refusal naming the
        /// action (a syntax error at the action's own column, or a trap) is the router saying it does not know
        /// it, which is what this test is asking. Anything else is a real failure and is rethrown.
        /// </summary>
        private bool AddRuleIfTheRouterHasTheAction(string path, List<string> absent,
            List<(string Path, string Id)> created, params string[] nameValuePairs)
        {
            try
            {
                created.Add((path, AddRule(path + "/add", nameValuePairs)));
                return true;
            }
            catch (Exception ex) when (ex is TikNoSuchCommandException || ex is TikCommandTrapException)
            {
                int i = Array.IndexOf(nameValuePairs, "action");
                absent.Add(path + " action=" + (i >= 0 && i + 1 < nameValuePairs.Length ? nameValuePairs[i + 1] : "?")
                           + " (" + ex.Message + ")");
                return false;
            }
        }

        /// <summary>
        /// <c>passthrough</c> is printed on every mangle action it applies to, on every transport — not only on
        /// <c>mark-packet</c>.
        /// </summary>
        /// <remarks>
        /// WinBox declares the field once, in the mark-packet pane of the mangle window's action deck, and lists it in
        /// the other panes (mark-connection, mark-routing, …) as <c>{name:'Passthrough',type:'alias'}</c>. WinBox native
        /// drops a field that belongs to another kind's pane, so a catalog that ignores the aliases drops passthrough
        /// from every mark-connection rule. Created over the command API (the entity does not map
        /// <c>new-connection-mark</c>), disabled.
        /// </remarks>
        [TestMethod]
        public void ManglePassthrough_IsReadOnEveryActionItAppliesTo()
        {
            const string marker = "t4n-passthroughprobe";
            SweepProbeRows("/ip/firewall/mangle", marker);
            var created = new List<string>();
            try
            {
                created.Add(AddRule("/ip/firewall/mangle/add", "chain", "prerouting", "action", "mark-packet",
                    "new-packet-mark", marker, "passthrough", "no", "disabled", "yes", "comment", marker));
                created.Add(AddRule("/ip/firewall/mangle/add", "chain", "prerouting", "action", "mark-connection",
                    "new-connection-mark", marker, "passthrough", "no", "disabled", "yes", "comment", marker));

                foreach (string id in created)
                {
                    var rule = Connection.LoadById<FirewallMangle>(id);
                    Assert.IsNotNull(rule, id);
                    Assert.AreEqual(false, rule.Passthrough.Value, $"{rule.Action}: passthrough ({rule.Passthrough.State})");
                }
            }
            finally
            {
                foreach (string id in created)
                    Connection.CreateCommandAndParameters("/ip/firewall/mangle/remove", TikSpecialProperties.Id, id).ExecuteNonQuery();
            }
        }

        /// <summary>Removes any rule left behind by an earlier run of this test.</summary>
        private void SweepProbeRows(string path, string marker)
        {
            try
            {
                var stale = Connection.CreateCommandAndParameters(path + "/print", "comment", marker)
                                      .ExecuteList()
                                      .Select(row => row.GetId())
                                      .ToList();
                foreach (string id in stale)
                    Connection.CreateCommandAndParameters(path + "/remove", TikSpecialProperties.Id, id)
                              .ExecuteNonQuery();
            }
            catch (Exception ex) { Console.WriteLine($"sweep of {path} failed: {ex.Message}"); }
        }

        /// <summary>Adds one rule over the command API and returns its <c>.id</c>.</summary>
        private string AddRule(string addPath, params string[] nameValuePairs)
            => Connection.CreateCommandAndParameters(addPath, nameValuePairs).ExecuteScalar();

        [TestMethod]
        public void ConnectionList_DirectCall_WillNotFail()
        {
            EnsureRawDialectIsApiSentences("CallCommandSync with API sentence rows");

            string[] command = new string[]
            {
                "/ip/firewall/connection/print",
                "?src-address=192.168.3.103"
            };
            var result = RawConnection.CallCommandSync(command);
        }

        [TestMethod]
        public void ConnectionList_CommandCall_WillNotFail()
        {
            var command = Connection.CreateCommandAndParameters("/ip/firewall/connection/print",
                "src-address", "192.168.3.103");
            var result = command.ExecuteList();
        }

        [TestMethod]
        public void ConnectionList_MapperCall_WillNotFail()
        {
            var result = Connection.LoadList<FirewallConnection>(
                Connection.CreateParameter("src-address", "192.168.3.103"));
        }

        /// <summary>
        /// A RouterOS 7 connection reports its four ports as fields of their own (src-port, dst-port, reply-src-port,
        /// reply-dst-port), bare numbers; RouterOS 6 prints the port in the address instead. Every transport reads them.
        /// </summary>
        [TestMethod]
        [SafeInParallelLegs]
        public void ConnectionList_ReadsThePorts()
        {
            EnsureMinRouterOsVersion(7, "connection port fields");
            var tcp = Connection.LoadList<FirewallConnection>(Connection.CreateParameter("protocol", "tcp"));
            if (tcp.Count == 0 && !ConnectionTrackingIsActive())
                Assert.Inconclusive("connection tracking is not active on this router, so it lists no connections");
            Assert.IsTrue(tcp.Count > 0, "no tcp connection through the router (the lab's BGP session is one)");
            foreach (var c in tcp)
            {
                string row = c.SrcAddress.Value + ":" + c.SrcPort.Value + " > " + c.DstAddress.Value + ":" + c.DstPort.Value
                    + " reply " + c.ReplySrcPort.Value + " > " + c.ReplyDstPort.Value;
                Assert.IsTrue(c.SrcPort.Value > 0 && c.DstPort.Value > 0, row);
                Assert.IsTrue(c.ReplySrcPort.Value > 0 && c.ReplyDstPort.Value > 0, row);
                Assert.IsFalse(c.SrcAddress.Value!.Contains(":") && !c.SrcAddress.Value.Contains("::"), "no port in the address on 7.x: " + row);
            }
            // Without NAT the reply direction mirrors the original one.
            Assert.IsTrue(tcp.Any(c => c.ReplySrcPort.Value == c.DstPort.Value && c.ReplyDstPort.Value == c.SrcPort.Value),
                string.Join(", ", tcp.Select(c => c.SrcPort.Value + ">" + c.DstPort.Value + "/" + c.ReplySrcPort.Value + ">" + c.ReplyDstPort.Value)));
        }

        // enabled=auto tracks only once a firewall rule needs it. Read over the binary API whatever the leg's transport is: it
        // decides whether the test applies, not what it measures.
        private static bool ConnectionTrackingIsActive()
        {
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
                return api.CreateCommand("/ip/firewall/connection/tracking/print").ExecuteSingleRow()
                    .GetResponseFieldOrDefault("active-ipv4", "true") == "true";
        }

        [TestMethod]
        public void FirewalTcpFilter_Issue51_WillNotFail()
        {
            var firewallItem = new FirewallFilter()
            {
                Action = FirewallFilter.ActionType.Drop,
                Chain = "forward",
                Comment = "test-tcp",
                Disabled = true,    // a traffic-path row: created disabled, the suite runs through this chain
                DstAddress = "8.8.8.8",
                DstPort = new TikValueList<TikPortRange>(53),
                Protocol = "tcp",
                SrcAddress = "1.1.1.1",
                SrcPort = new TikValueList<TikPortRange>(22),
            };
            SaveTracked(firewallItem);

            Connection.Delete(firewallItem);
        }

        [TestMethod]
        public void FirewalTcpFilterAccept_Issue51_WillNotFail()
        {
            var firewallItem = new FirewallFilter()
            {
                Action = FirewallFilter.ActionType.Accept, //default value
                Chain = "forward",
                Comment = "test-tcp",
                Disabled = true,    // a traffic-path row: created disabled, the suite runs through this chain
                DstAddress = "8.8.8.8",
                DstPort = new TikValueList<TikPortRange>(53),
                Protocol = "tcp",
                SrcAddress = "1.1.1.1",
                SrcPort = new TikValueList<TikPortRange>(22),
            };
            SaveTracked(firewallItem);

            Connection.Delete(firewallItem);
        }

        [TestMethod]
        public void FirewalTcpFilterAccept_BytesAndPackets_NotZero()
        {
            // Previously gated on CLI: CLI now uses two-query (detail + stats) merge, so counters
            // (bytes/packets) are available on all transports including Telnet.

            // pre-cleanup: remove leftovers that would absorb traffic before the test rule
            foreach (var leftover in Connection.LoadAll<FirewallFilter>()
                .Where(f => f.Comment == "test-tcp" && f.Chain == "input"))
                Connection.Delete(leftover);

            var firewallItem = new FirewallFilter()
            {
                Action = FirewallFilter.ActionType.Accept, //default value
                Chain = "input",
                Comment = "test-tcp",
            };
            SaveTracked(firewallItem);

            try
            {
                // This used to be "read once, sleep 1 s, read again and assert", and that is a race
                // the test lost whenever it ran in the full suite. RouterOS does not start matching a rule
                // against traffic the instant `add` returns (the record's ready flag flips a moment later),
                // and the traffic in the window is only whatever this test itself sends. Standalone that is
                // plenty — the connection is opened fresh, so a TCP handshake plus login crosses the input
                // chain — but in the full suite the connection is already open and two small reads were all
                // the rule ever saw, both of them before it went live. Measured on winboxnative: 0/0, 0/0,
                // then 1 packet / 140 bytes.
                //
                // So drive it rather than sleep on it: each pass sends a read (that read *is* the traffic)
                // and re-checks. Fast on a healthy router, and still a loud failure if the counters truly
                // never move — which is the thing this test exists to catch.
                FirewallFilter tmp;
                DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                while (true)
                {
                    Connection.LoadAll<FirewallFilter>();   // traffic through the input chain
                    tmp = Connection.LoadById<FirewallFilter>(firewallItem.Id);
                    if (tmp.Bytes != 0 && tmp.Packets != 0) break;
                    if (DateTime.UtcNow >= deadline)
                    {
                        DumpCounterDiagnostics(firewallItem.Id);
                        break;
                    }
                    System.Threading.Thread.Sleep(250);
                }

                Assert.AreNotEqual(0, tmp.Bytes, "rule never counted any bytes");
                Assert.AreNotEqual(0, tmp.Packets, "rule never counted any packets");
            }
            finally
            {
                Connection.Delete(firewallItem);
            }
        }

        [TestMethod]
        public void FirewallServicePort_LoadAll_WillNotFail()
        {
            Connection.LoadList<FirewalServicePort>();
        }

        [TestMethod]
        public void FirewallFilter_ConnectionState_FlagsRead_WillNotFail()
        {
            // Verifies that a comma-separated connection-state value (e.g. "established,related")
            // is correctly parsed into a [Flags] enum (issue #94 / #79).
            var filter = new FirewallFilter()
            {
                Action = FirewallFilter.ActionType.Accept,
                Chain = "forward",
                Comment = "test-flags-read",
                Disabled = true,    // a traffic-path row: created disabled, the suite runs through this chain
                ConnectionState = new TikValueList<FirewallConnectionState>(FirewallConnectionState.Established, FirewallConnectionState.Related),
            };
            SaveTracked(filter);
            try
            {
                var loaded = Connection.LoadById<FirewallFilter>(filter.Id);
                Assert.AreEqual(filter.ConnectionState, loaded.ConnectionState, "the same states, in any order");
                Assert.IsFalse(loaded.ConnectionState.Value.Contains(FirewallConnectionState.Invalid));
            }
            finally
            {
                Connection.Delete(filter);
            }
        }

        [TestMethod]
        public void FirewallFilter_ConnectionState_FlagsWrite_WillNotFail()
        {
            // Verifies that a list of states is written as the router's comma-separated words (issue #94 / #79).
            var filter = new FirewallFilter()
            {
                Action = FirewallFilter.ActionType.Drop,
                Chain = "forward",
                Comment = "test-flags-write",
                Disabled = true,    // a traffic-path row: created disabled, the suite runs through this chain
                ConnectionState = new TikValueList<FirewallConnectionState>(FirewallConnectionState.New, FirewallConnectionState.Invalid),
            };
            SaveTracked(filter);
            try
            {
                var loaded = Connection.LoadById<FirewallFilter>(filter.Id);
                Assert.IsTrue(loaded.ConnectionState.Value.Contains(FirewallConnectionState.New));
                Assert.IsTrue(loaded.ConnectionState.Value.Contains(FirewallConnectionState.Invalid));
            }
            finally
            {
                Connection.Delete(filter);
            }
        }

        [TestMethod]
        public void FirewallFilter_ConnectionState_NotNegation_RoundTrips()
        {
            // RouterOS represents a negated connection-state match as a single '!' on the whole value
            // ("!established,related"). WinBox native carries the negation as a separate 'not' flag key, the
            // CLI/API as the literal '!' string — every transport must surface the same '!'-prefixed value.
            // Driven at the raw-command level because '!established' is not a [Flags] enum value (so the
            // FirewallFilter entity / LoadAll cannot be used here).
            const string comment = "test-cs-not";
            RemoveFirewallFilterByComment(comment);

            string id = Connection.CreateCommandAndParameters("/ip/firewall/filter/add",
                "chain", "forward", "action", "accept",
                "connection-state", "!established,related", "comment", comment).ExecuteScalar();
            Assert.IsFalse(string.IsNullOrWhiteSpace(id), "add did not return an id");
            try
            {
                var row = Connection.CreateCommandAndParameters("/ip/firewall/filter/print",
                    TikCommandParameterFormat.Filter, "comment", comment).ExecuteSingleRow();
                string cs = row.GetResponseField("connection-state");

                StringAssert.StartsWith(cs, "!",
                    $"negation '!' prefix lost on transport '{ResolveConnectionType()}' (got '{cs}')");
                StringAssert.Contains(cs, "established");
                StringAssert.Contains(cs, "related");
            }
            finally
            {
                RemoveFirewallFilterByComment(comment);
            }
        }

        /// <summary>
        /// The entity end of the same thing: a negated matcher assigned with <c>TikNegatableField&lt;T&gt;.Not</c>, or a
        /// string in the router's <c>"!x"</c> spelling, reaches the router with its <c>!</c> and reads back as <c>IsNegated</c> — an address, an interface, a port list and a
        /// <c>[Flags]</c> set, each of which a transport encodes differently (WinBox native: the <c>not</c> flag).
        /// </summary>
        [TestMethod]
        public void FirewallFilter_NegatedMatchers_RoundTripThroughTheEntity()
        {
            const string comment = "t4n-negated-matchers";
            RemoveFirewallFilterByComment(comment);
            var filter = new FirewallFilter
            {
                Chain = "forward",
                Action = FirewallFilter.ActionType.Accept,
                Disabled = true,
                Comment = comment,
                Protocol = "tcp",
                SrcAddress = TikNegatableField<string>.Not("10.0.0.0/8"),
                InInterface = "!ether1",          // the router's own spelling: Not("ether1")
                DstPort = TikNegatableField<TikValueList<TikPortRange>>.Not(new TikValueList<TikPortRange>(22, 8291)),
                ConnectionState = TikNegatableField<TikValueList<FirewallConnectionState>>.Not(
                    new TikValueList<FirewallConnectionState>(FirewallConnectionState.Established, FirewallConnectionState.Related)),
            };
            try
            {
                SaveTracked(filter);
                var loaded = Connection.LoadById<FirewallFilter>(filter.Id);

                Assert.AreEqual(filter.SrcAddress, loaded.SrcAddress, $"src-address on {ResolveConnectionType()}");
                Assert.AreEqual(filter.InInterface, loaded.InInterface, $"in-interface on {ResolveConnectionType()}");
                Assert.AreEqual(filter.DstPort, loaded.DstPort, $"dst-port on {ResolveConnectionType()}");
                Assert.AreEqual(filter.ConnectionState, loaded.ConnectionState, $"connection-state on {ResolveConnectionType()}");

                loaded.SrcAddress = loaded.SrcAddress.WithoutNegation();
                Connection.Save(loaded);
                var again = Connection.LoadById<FirewallFilter>(filter.Id);
                Assert.IsTrue(again.SrcAddress == "10.0.0.0/8", $"dropping the '!' on {ResolveConnectionType()}: {again.SrcAddress}");
                Assert.IsTrue(again.DstPort.IsNegated, "an untouched negation stays");
            }
            finally
            {
                RemoveFirewallFilterByComment(comment);
            }
        }

        /// <summary>
        /// A filter value is literal on every transport: <c>?src-address=!10.0.0.0/8</c> asks for the rule whose value
        /// IS <c>!10.0.0.0/8</c>, as the API, REST and WinBox native answer it. "Not equal" is the query stack's
        /// <c>?#!</c>, which also matches a rule with no src-address at all.
        /// </summary>
        [TestMethod]
        public void FirewallFilter_ABangInAFilterValueIsLiteral()
        {
            const string comment = "t4n-bang-filter";
            const string chain = "t4n-bang-filter";
            RemoveFirewallFilterByComment(comment);
            FirewallFilter Rule(TikNegatableField<string> srcAddress) => new FirewallFilter
            {
                Chain = chain,
                Action = FirewallFilter.ActionType.Accept,
                Disabled = true,
                Comment = comment,
                SrcAddress = srcAddress,
            };
            var negated = Rule(TikNegatableField<string>.Not("10.0.0.0/8"));
            var plain = Rule("10.0.0.0/8");
            var none = Rule(default(TikNegatableField<string>));
            try
            {
                SaveTracked(negated);
                SaveTracked(plain);
                SaveTracked(none);

                string[] Ids(params ITikCommandParameter[] filters) => Connection
                    .LoadList<FirewallFilter>(new[] { Connection.CreateParameter("chain", chain, TikCommandParameterFormat.Filter) }
                        .Concat(filters).ToArray())
                    .Select(r => r.Id).OrderBy(id => id).ToArray();
                string[] Expect(params FirewallFilter[] rules) => rules.Select(r => r.Id).OrderBy(id => id).ToArray();

                CollectionAssert.AreEqual(Expect(negated),
                    Ids(Connection.CreateParameter("src-address", "!10.0.0.0/8", TikCommandParameterFormat.Filter)),
                    $"'!10.0.0.0/8' as a value on {ResolveConnectionType()}");
                CollectionAssert.AreEqual(Expect(plain),
                    Ids(Connection.CreateParameter("src-address", "10.0.0.0/8", TikCommandParameterFormat.Filter)),
                    $"'10.0.0.0/8' on {ResolveConnectionType()}");
                CollectionAssert.AreEqual(Expect(negated, none),
                    Ids(Connection.CreateParameter("src-address", "10.0.0.0/8", TikCommandParameterFormat.Filter),
                        Connection.CreateParameter("#!", "", TikCommandParameterFormat.Filter)),
                    $"'?#!' (not equal) on {ResolveConnectionType()}");
            }
            finally
            {
                RemoveFirewallFilterByComment(comment);
            }
        }

        /// <summary>
        /// connection-rate and connection-bytes are low-high ranges, spelled out as the API prints them, and
        /// connection-limit is limit,netmask: the CLI abbreviates the rate (<c>0-100k</c>) and WinBox native keeps
        /// each of the three in two keys.
        /// </summary>
        [TestMethod]
        public void FirewallFilter_ConnectionRanges_RoundTrip()
        {
            const string comment = "t4n-connection-ranges";
            RemoveFirewallFilterByComment(comment);
            var filter = new FirewallFilter
            {
                Chain = "forward",
                Action = FirewallFilter.ActionType.Accept,
                Disabled = true,
                Comment = comment,
                Protocol = "tcp",
                ConnectionRate = TikNegatableField<string>.Not("1500-2000000"),
                ConnectionBytes = "2000000-0",
                ConnectionLimit = TikNegatableField<string>.Not("10,24"),
            };
            try
            {
                SaveTracked(filter);
                var loaded = Connection.LoadById<FirewallFilter>(filter.Id);

                Assert.AreEqual(filter.ConnectionRate, loaded.ConnectionRate, $"connection-rate on {ResolveConnectionType()}");
                Assert.AreEqual(filter.ConnectionBytes, loaded.ConnectionBytes, $"connection-bytes on {ResolveConnectionType()}");
                Assert.AreEqual(filter.ConnectionLimit, loaded.ConnectionLimit, $"connection-limit on {ResolveConnectionType()}");
            }
            finally
            {
                RemoveFirewallFilterByComment(comment);
            }
        }

        /// <summary>
        /// NAT to-ports is one port or one range (<c>8000-8010</c>), and dst-port a port list: both round-trip on every
        /// transport.
        /// </summary>
        [TestMethod]
        public void FirewallNat_ToPortsRange_AndDstPortList_RoundTrip()
        {
            const string comment = "t4n-nat-to-ports";
            RemoveNatByComment(comment);
            var nat = new FirewallNat
            {
                Chain = "dstnat",
                Action = "dst-nat",
                Disabled = true,
                Comment = comment,
                Protocol = "tcp",
                DstPort = new TikValueList<TikPortRange>(80, new TikPortRange(8080, 8090)),
                ToAddresses = "192.0.2.1",
                ToPorts = new TikPortRange(8000, 8010),
            };
            try
            {
                SaveTracked(nat);
                var loaded = Connection.LoadById<FirewallNat>(nat.Id);

                Assert.AreEqual(nat.ToPorts, loaded.ToPorts, $"to-ports on {ResolveConnectionType()}");
                Assert.AreEqual(nat.DstPort, loaded.DstPort, $"dst-port on {ResolveConnectionType()}");

                loaded.ToPorts = new TikPortRange(9000);
                Connection.Save(loaded);
                Assert.AreEqual("9000", Connection.LoadById<FirewallNat>(nat.Id).ToPorts.ToString(), $"single to-port on {ResolveConnectionType()}");
            }
            finally
            {
                RemoveNatByComment(comment);
            }
        }

        /// <summary>
        /// NAT's per-action fields — randomise-ports (endpoint-independent-nat), same-not-by-dst (same) and the SOCKS5
        /// target (socksify) — round-trip on every transport. The router refuses randomise-ports on any other action, so
        /// it is cleared before the action changes.
        /// </summary>
        [TestMethod]
        public void FirewallNat_ActionSpecificFields_RoundTrip()
        {
            EnsureRouterOsHas<FirewallNat>(nameof(FirewallNat.RandomisePorts), nameof(FirewallNat.Socks5Server));
            const string comment = "t4n-nat-action-fields";
            RemoveNatByComment(comment);
            var nat = new FirewallNat
            {
                Chain = "srcnat",
                Action = "endpoint-independent-nat",
                Disabled = true,
                Comment = comment,
                Protocol = "udp",
                ToAddresses = "192.0.2.1",
                RandomisePorts = true,
            };
            try
            {
                SaveTracked(nat);
                var loaded = Connection.LoadById<FirewallNat>(nat.Id);
                Assert.AreEqual(true, loaded.RandomisePorts.Value, $"randomise-ports on {ResolveConnectionType()}");

                loaded.RandomisePorts = false;
                loaded.Action = "socksify";
                loaded.Protocol = "tcp";
                loaded.Socks5Server = "192.0.2.2";
                loaded.Socks5Port = 1080;
                Connection.Save(loaded);
                loaded = Connection.LoadById<FirewallNat>(nat.Id);
                Assert.AreEqual("192.0.2.2", loaded.Socks5Server.Value, $"socks5-server on {ResolveConnectionType()}");
                Assert.AreEqual(1080, loaded.Socks5Port.Value, $"socks5-port on {ResolveConnectionType()}");

                loaded.Action = "same";
                loaded.SameNotByDst = true;
                Connection.Save(loaded);
                Assert.AreEqual(true, Connection.LoadById<FirewallNat>(nat.Id).SameNotByDst.Value, $"same-not-by-dst on {ResolveConnectionType()}");
            }
            finally
            {
                RemoveNatByComment(comment);
            }
        }

        /// <summary>
        /// Mangle's own fields — what an action writes, and the matchers the filter does not have — round-trip on every
        /// transport, next to the matchers it shares with the filter.
        /// </summary>
        [TestMethod]
        public void FirewallMangle_ActionAndMatcherFields_RoundTrip()
        {
            EnsureRouterOsHas<FirewallMangle>(nameof(FirewallMangle.Realm), nameof(FirewallMangle.Tos));
            const string comment = "t4n-mangle-fields";
            RemoveByComment("/ip/firewall/mangle", comment);
            var rules = new[]
            {
                new FirewallMangle
                {
                    Chain = "prerouting", Action = FirewallMangle.ActionType.MarkConnection, Disabled = true, Comment = comment,
                    NewConnectionMark = "t4n-cm", Passthrough = true, Protocol = "tcp",
                    ConnectionNatState = TikNegatableField<TikValueList<FirewallConnectionNatState>>.Not(
                        new TikValueList<FirewallConnectionNatState>(FirewallConnectionNatState.Srcnat)),
                    Realm = TikNegatableField<string>.Not("5"),
                    DstPort = new TikValueList<TikPortRange>(443),
                    InInterfaceList = "all",
                    Limit = "1000000,5:bit",
                    IpsecPolicy = "in,none",
                },
                new FirewallMangle
                {
                    Chain = "forward", Action = FirewallMangle.ActionType.ChangeMms, Disabled = true, Comment = comment,
                    Protocol = "tcp", NewMss = "clamp-to-pmtu",
                    TcpFlags = new TikValueList<TikNegatableValue<FirewallTcpFlag>>(FirewallTcpFlag.Syn),
                },
                new FirewallMangle
                {
                    Chain = "prerouting", Action = FirewallMangle.ActionType.ChangeDscp, Disabled = true, Comment = comment,
                    NewDscp = 46,
                },
                new FirewallMangle
                {
                    Chain = "prerouting", Action = FirewallMangle.ActionType.SniffTzsp, Disabled = true, Comment = comment,
                    SniffTarget = "192.0.2.9", SniffTargetPort = 4000,
                },
                new FirewallMangle
                {
                    Chain = "prerouting", Action = FirewallMangle.ActionType.Route, Disabled = true, Comment = comment,
                    RouteDst = "192.0.2.1",
                },
                new FirewallMangle
                {
                    Chain = "prerouting", Action = FirewallMangle.ActionType.ChangeTtl, Disabled = true, Comment = comment,
                    NewTtl = "increment:1",
                },
            };
            try
            {
                foreach (var rule in rules)
                    SaveTracked(rule);
                string on = " on " + ResolveConnectionType();
                foreach (var rule in rules)
                    Assert.AreEqual(rule.Action, Connection.LoadById<FirewallMangle>(rule.Id).Action, "action" + on);

                var mark = Connection.LoadById<FirewallMangle>(rules[0].Id);
                Assert.AreEqual(rules[0].NewConnectionMark, mark.NewConnectionMark, "new-connection-mark" + on);
                Assert.AreEqual(rules[0].ConnectionNatState, mark.ConnectionNatState, "connection-nat-state" + on);
                Assert.AreEqual(rules[0].Realm, mark.Realm, "realm" + on);
                Assert.AreEqual(rules[0].DstPort, mark.DstPort, "dst-port" + on);
                Assert.AreEqual(rules[0].InInterfaceList, mark.InInterfaceList, "in-interface-list" + on);
                Assert.AreEqual(rules[0].Limit, mark.Limit, "limit" + on);
                Assert.AreEqual(rules[0].IpsecPolicy, mark.IpsecPolicy, "ipsec-policy" + on);

                var mss = Connection.LoadById<FirewallMangle>(rules[1].Id);
                Assert.AreEqual(rules[1].NewMss, mss.NewMss, "new-mss" + on);
                Assert.AreEqual(rules[1].TcpFlags, mss.TcpFlags, "tcp-flags" + on);

                Assert.AreEqual(rules[2].NewDscp, Connection.LoadById<FirewallMangle>(rules[2].Id).NewDscp, "new-dscp" + on);

                var sniff = Connection.LoadById<FirewallMangle>(rules[3].Id);
                Assert.AreEqual(rules[3].SniffTarget, sniff.SniffTarget, "sniff-target" + on);
                Assert.AreEqual(rules[3].SniffTargetPort, sniff.SniffTargetPort, "sniff-target-port" + on);

                Assert.AreEqual(rules[4].RouteDst, Connection.LoadById<FirewallMangle>(rules[4].Id).RouteDst, "route-dst" + on);
                Assert.AreEqual(rules[5].NewTtl, Connection.LoadById<FirewallMangle>(rules[5].Id).NewTtl, "new-ttl" + on);
            }
            finally
            {
                RemoveByComment("/ip/firewall/mangle", comment);
            }
        }

        /// <summary>
        /// The matchers the filter shares with mangle — interface and bridge-port lists, realm, connection-nat-state,
        /// priority, tos, tls-host, ipsec-policy, limit, dst-limit and the log flag — round-trip on every transport, most
        /// of them negated. WinBox native keeps limit and dst-limit in a group of boxes each, and ipsec-policy in two.
        /// </summary>
        [TestMethod]
        public void FirewallFilter_SharedMatchers_RoundTrip()
        {
            EnsureRouterOsHas<FirewallFilter>(nameof(FirewallFilter.Realm), nameof(FirewallFilter.Tos));
            const string comment = "t4n-filter-shared";
            RemoveByComment("/ip/firewall/filter", comment);
            var filter = new FirewallFilter
            {
                Chain = "forward", Action = FirewallFilter.ActionType.Accept, Disabled = true, Comment = comment,
                Protocol = "tcp",
                ConnectionNatState = TikNegatableField<TikValueList<FirewallConnectionNatState>>.Not(
                    new TikValueList<FirewallConnectionNatState>(FirewallConnectionNatState.Srcnat, FirewallConnectionNatState.Dstnat)),
                Realm = TikNegatableField<string>.Not("5"),
                InInterfaceList = TikNegatableField<string>.Not("all"),
                OutInterfaceList = "all",
                InBridgePortList = TikNegatableField<string>.Not("all"),
                OutBridgePortList = "all",
                Priority = TikNegatableField<string>.Not("3"),
                Tos = "0xA",
                TlsHost = TikNegatableField<string>.Not("t4n.example"),
                IpsecPolicy = "in,ipsec",
                Log = true,
                Limit = TikNegatableField<string>.Not("7/1h,3:packet"),
                DstLimit = "30/1m,5,addresses-and-dst-port/10s",
            };
            try
            {
                SaveTracked(filter);
                var loaded = Connection.LoadById<FirewallFilter>(filter.Id);
                string on = " on " + ResolveConnectionType();
                Assert.AreEqual(filter.ConnectionNatState, loaded.ConnectionNatState, "connection-nat-state" + on);
                Assert.AreEqual(filter.Realm, loaded.Realm, "realm" + on);
                Assert.AreEqual(filter.InInterfaceList, loaded.InInterfaceList, "in-interface-list" + on);
                Assert.AreEqual(filter.OutInterfaceList, loaded.OutInterfaceList, "out-interface-list" + on);
                Assert.AreEqual(filter.InBridgePortList, loaded.InBridgePortList, "in-bridge-port-list" + on);
                Assert.AreEqual(filter.OutBridgePortList, loaded.OutBridgePortList, "out-bridge-port-list" + on);
                Assert.AreEqual(filter.Priority, loaded.Priority, "priority" + on);
                Assert.AreEqual(filter.Tos, loaded.Tos, "tos" + on);
                Assert.AreEqual(filter.TlsHost, loaded.TlsHost, "tls-host" + on);
                Assert.AreEqual(filter.IpsecPolicy, loaded.IpsecPolicy, "ipsec-policy" + on);
                Assert.AreEqual(filter.Log, loaded.Log, "log" + on);
                Assert.AreEqual(filter.Limit, loaded.Limit, "limit" + on);
                Assert.AreEqual(filter.DstLimit, loaded.DstLimit, "dst-limit" + on);
            }
            finally
            {
                RemoveByComment("/ip/firewall/filter", comment);
            }
        }

        /// <summary>
        /// Raw takes a <c>!</c> on the bridge ports and their lists, limit and packet-mark like the filter does, although
        /// its WinBox window draws no <c>not</c> box for them.
        /// </summary>
        [TestMethod]
        public void FirewallRaw_NegatedMatchers_RoundTrip()
        {
            EnsureRouterOsHas<FirewallRaw>(nameof(FirewallRaw.Tos));
            const string comment = "t4n-raw-negated";
            RemoveByComment("/ip/firewall/raw", comment);
            var raw = new FirewallRaw
            {
                Chain = "prerouting", Action = FirewallRaw.ActionType.Passthrough, Disabled = true, Comment = comment,
                InBridgePort = TikNegatableField<string>.Not("ether1"),
                OutBridgePort = TikNegatableField<string>.Not("ether1"),
                InBridgePortList = TikNegatableField<string>.Not("all"),
                OutBridgePortList = TikNegatableField<string>.Not("all"),
                Limit = TikNegatableField<string>.Not("10,5:packet"),
                PacketMark = TikNegatableField<string>.Not("t4n-pm"),
                IpsecPolicy = "out,none",
                DstLimit = "1000,8,src-address/1m",
                Tos = TikNegatableField<string>.Not("0xBC/0xF0"),
            };
            try
            {
                SaveTracked(raw);
                var loaded = Connection.LoadById<FirewallRaw>(raw.Id);
                string on = " on " + ResolveConnectionType();
                Assert.AreEqual(raw.InBridgePort, loaded.InBridgePort, "in-bridge-port" + on);
                Assert.AreEqual(raw.OutBridgePort, loaded.OutBridgePort, "out-bridge-port" + on);
                Assert.AreEqual(raw.InBridgePortList, loaded.InBridgePortList, "in-bridge-port-list" + on);
                Assert.AreEqual(raw.OutBridgePortList, loaded.OutBridgePortList, "out-bridge-port-list" + on);
                Assert.AreEqual(raw.Limit, loaded.Limit, "limit" + on);
                Assert.AreEqual(raw.PacketMark, loaded.PacketMark, "packet-mark" + on);
                Assert.AreEqual(raw.IpsecPolicy, loaded.IpsecPolicy, "ipsec-policy" + on);
                Assert.AreEqual(raw.DstLimit, loaded.DstLimit, "dst-limit" + on);
                Assert.AreEqual(raw.Tos, loaded.Tos, "tos" + on);
            }
            finally
            {
                RemoveByComment("/ip/firewall/raw", comment);
            }
        }

        /// <summary>
        /// limit, dst-limit and ipsec-policy — the values WinBox native keeps as a group of boxes each — round-trip on
        /// filter, mangle and raw on every lab router, RouterOS 6 included, and so do raw's bridge port and packet-mark,
        /// whose keys its WinBox window does not declare. The tests above also write realm and tos,
        /// which 6.49 lacks, so this is the one that covers the groups there.
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void TheGroupedMatchersRoundTripOnEveryVersion()
        {
            const string comment = "t4n-grouped-matchers";
            var limit = TikNegatableField<string>.Not("10,5:packet");
            const string dstLimit = "30/1m,5,addresses-and-dst-port/10s";
            const string ipsecPolicy = "in,ipsec";
            string on = " on " + ResolveConnectionType() + " / RouterOS " + GetMikrotikVersion();
            foreach (string menu in new[] { "/ip/firewall/filter", "/ip/firewall/mangle", "/ip/firewall/raw" })
                RemoveByComment(menu, comment);
            try
            {
                var filter = new FirewallFilter
                {
                    Chain = "forward", Action = FirewallFilter.ActionType.Accept, Disabled = true, Comment = comment,
                    Limit = limit, DstLimit = dstLimit, IpsecPolicy = ipsecPolicy,
                };
                SaveTracked(filter);
                var readFilter = Connection.LoadById<FirewallFilter>(filter.Id);
                Assert.AreEqual(filter.Limit, readFilter.Limit, "filter limit" + on);
                Assert.AreEqual(filter.DstLimit, readFilter.DstLimit, "filter dst-limit" + on);
                Assert.AreEqual(filter.IpsecPolicy, readFilter.IpsecPolicy, "filter ipsec-policy" + on);

                var mangle = new FirewallMangle
                {
                    Chain = "prerouting", Action = FirewallMangle.ActionType.Passthrough, Disabled = true, Comment = comment,
                    Limit = limit, DstLimit = dstLimit, IpsecPolicy = ipsecPolicy,
                };
                SaveTracked(mangle);
                var readMangle = Connection.LoadById<FirewallMangle>(mangle.Id);
                Assert.AreEqual(mangle.Limit, readMangle.Limit, "mangle limit" + on);
                Assert.AreEqual(mangle.DstLimit, readMangle.DstLimit, "mangle dst-limit" + on);
                Assert.AreEqual(mangle.IpsecPolicy, readMangle.IpsecPolicy, "mangle ipsec-policy" + on);

                var raw = new FirewallRaw
                {
                    Chain = "prerouting", Action = FirewallRaw.ActionType.Passthrough, Disabled = true, Comment = comment,
                    Limit = limit, DstLimit = dstLimit, IpsecPolicy = ipsecPolicy,
                    // keys raw's WinBox window does not declare (shipped for native)
                    InBridgePort = TikNegatableField<string>.Not("ether1"), PacketMark = TikNegatableField<string>.Not("t4n-pm"),
                };
                SaveTracked(raw);
                var readRaw = Connection.LoadById<FirewallRaw>(raw.Id);
                Assert.AreEqual(raw.Limit, readRaw.Limit, "raw limit" + on);
                Assert.AreEqual(raw.DstLimit, readRaw.DstLimit, "raw dst-limit" + on);
                Assert.AreEqual(raw.IpsecPolicy, readRaw.IpsecPolicy, "raw ipsec-policy" + on);
                Assert.AreEqual(raw.InBridgePort, readRaw.InBridgePort, "raw in-bridge-port" + on);
                Assert.AreEqual(raw.PacketMark, readRaw.PacketMark, "raw packet-mark" + on);
            }
            finally
            {
                foreach (string menu in new[] { "/ip/firewall/filter", "/ip/firewall/mangle", "/ip/firewall/raw" })
                    RemoveByComment(menu, comment);
            }
        }

        private void RemoveByComment(string menu, string comment)
        {
            var rows = Connection.CreateCommandAndParameters(menu + "/print",
                TikCommandParameterFormat.Filter, "comment", comment).ExecuteList();
            foreach (var r in rows)
                Connection.CreateCommandAndParameters(menu + "/remove",
                    ".id", r.GetResponseField(".id")).ExecuteNonQuery();
        }

        private void RemoveNatByComment(string comment)
        {
            var rows = Connection.CreateCommandAndParameters("/ip/firewall/nat/print",
                TikCommandParameterFormat.Filter, "comment", comment).ExecuteList();
            foreach (var r in rows)
                Connection.CreateCommandAndParameters("/ip/firewall/nat/remove",
                    ".id", r.GetResponseField(".id")).ExecuteNonQuery();
        }

        // Prints the raw row behind the counters, plus (on WinBox native) how many handlers the .jg catalog
        // supplied. A catalog that did not load leaves the connection on the seed table, where the getall
        // stats bit is never set and the counter fields simply do not arrive — indistinguishable from zeros
        // unless the raw row is inspected.
        private void DumpCounterDiagnostics(string id)
        {
            var native = Connection as tik4net.WinboxNative.WinboxNativeConnection;
            if (native != null)
                Console.WriteLine($"  catalog handlers: {native.CatalogHandlerCount}");
            try
            {
                var row = Connection.CreateCommandAndParameters("/ip/firewall/filter/print",
                    TikCommandParameterFormat.Filter, ".id", id).ExecuteSingleRow();
                Console.WriteLine("  raw row: " + string.Join(", ",
                    row.Words.Select(w => w.Key + "=" + w.Value)));
            }
            catch (Exception ex) { Console.WriteLine("  raw row unavailable: " + ex.Message); }
        }

        // Removes every /ip/firewall/filter rule carrying the given comment via raw commands (no entity
        // mapping — a '!'-negated connection-state cannot be parsed into the FirewallFilter [Flags] enum).
        private void RemoveFirewallFilterByComment(string comment)
        {
            var rows = Connection.CreateCommandAndParameters("/ip/firewall/filter/print",
                TikCommandParameterFormat.Filter, "comment", comment).ExecuteList();
            foreach (var r in rows)
                Connection.CreateCommandAndParameters("/ip/firewall/filter/remove",
                    ".id", r.GetResponseField(".id")).ExecuteNonQuery();
        }
    }
}
