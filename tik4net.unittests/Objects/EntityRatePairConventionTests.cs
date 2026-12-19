using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net;
using tik4net.Objects;

namespace tik4net.unittests.Objects
{
    /// <summary>
    /// Holds the line on the rule that a paired rate field is <see cref="TikRatePair"/>, never
    /// <c>string</c> — the counterpart of <see cref="EntityDurationConventionTests"/> one notation over.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rule exists for the same reason: verified on RouterOS 7.24, <c>/queue/simple max-limit</c> reads
    /// <c>1000000/2000000</c> over the binary API and <c>1M/2M</c> over the CLI transports, while the
    /// single-valued <c>/queue/tree max-limit</c> reads the same on both and stays a plain <c>long</c>. It
    /// is the pairing that changes the spelling, not the magnitude.
    /// </para>
    /// <para>
    /// <b>Neither the field's name nor the shape of its value can decide this, which is why the
    /// classification below is two explicit lists.</b> One <c>/queue/simple</c> row, read live, carries
    /// eight fields written <c>a/b</c> and only four of them are rates:
    /// <c>queue=default-small/default-small</c> is a pair of queue-type NAMES, <c>priority=8/8</c> a pair of
    /// small integers, <c>bucket-size=0.1/0.1</c> a pair of DECIMALS that <see cref="TikDataRate"/> would
    /// truncate, and <c>burst-time=0s/0s</c> a pair of durations. In the other direction the rate-sounding
    /// names are mostly not pairs at all: measured on the lab router,
    /// <c>/interface/ethernet/monitor rate</c> is <c>1Gbps</c> — a link speed whose unit
    /// <see cref="TikDataRate.TryParse"/> rejects outright, since its suffixes are <c>k M G T</c> and not
    /// <c>Mbps</c> — and <c>/ip/settings icmp-rate-mask</c> is the hex bitmask <c>0x1818</c>.
    /// </para>
    /// <para>
    /// So the test is a <b>ratchet</b>, like the duration one: <see cref="PendingTikRatePair"/> lists real
    /// paired rate fields still declared <c>string?</c> and tolerates them, <see cref="NotRatePairs"/> lists
    /// the ones that must stay <c>string</c> permanently and why, and anything outside both fails. The
    /// backlog is short because most candidates turned out to belong on the second list — which is the
    /// finding, not an accident of effort.
    /// </para>
    /// <para>
    /// <b>Where each classification comes from.</b> The <c>/queue/simple</c>, <c>/ip/settings</c> and
    /// <c>/interface/ethernet</c> entries were read from a live router. The wireless, CapsMan and Hotspot
    /// ones could not be: this lab CHR has no wireless hardware and no <c>/interface/wireless</c> menu at
    /// all, so those are classified from the values the RouterOS menu accepts, which is enough to settle
    /// "is this one value or several" even when it cannot settle a magnitude.
    /// </para>
    /// </remarks>
    [TestClass]
    public class EntityRatePairConventionTests
    {
        /// <summary>
        /// Fields whose wire name reads like a rate but which are <b>not</b> a pair of rates, and must stay
        /// <c>string</c>. Grouped by what they actually are.
        /// </summary>
        private static readonly Dictionary<string, string[]> NotRatePairs =
            new Dictionary<string, string[]>
            {
                // ── Lists of modulation rates, not a pair ───────────────────────────────────────────
                // 'rates' names a CAPsMAN rates profile. The rate and MCS lists themselves are
                // TikValueList<WirelessRate>, <WirelessHtMcs> and <string>, which the rule does not look at.
                ["CapsManConfiguration"] = new[] { "rates" },
                ["CapsManInterface"] = new[] { "rates" },
                // 'tx-rate-set' is a list; 'tx-rate'/'rx-rate' are ONE link rate each, spelled with the
                // modulation ('HT20-SGI 65Mbps') — not a pair, and not a bare magnitude either. Two
                // separate fields for the two directions is the router's own model here, and pairing them
                // ourselves would invent a field it does not have.
                ["CapsManRegistrationTable"] = new[] { "tx-rate", "rx-rate", "tx-rate-set" },
                ["WifiRegistrationTable"] = new[] { "tx-rate", "rx-rate" },
                // 'strength-at-rates' is a list of signal@rate readings.
                ["WirelessRegistrationTable"] = new[] { "tx-rate", "rx-rate", "strength-at-rates" },
                ["InterfaceWireless"] = new[]
                {
                    // A single rate, or the word 'disabled'.
                    "tdma-override-rate",
                    // Enums. The name is the whole trap: neither is a rate.
                    "rate-selection",   // advanced | legacy
                    "rate-set",         // configured | default
                    // A byte count [0..8192], one value.
                    "ht-amsdu-limit",
                },

                // ── One string packing several values ───────────────────────────────────────────────
                // 'rx-rate[/tx-rate] [rx-burst-rate/tx-burst-rate] [rx-burst-threshold/tx-burst-threshold]
                // [rx-burst-time/tx-burst-time] [priority] [rx-rate-min/tx-rate-min]' — up to six pairs in
                // one field. A TikRatePair would read the first pair and silently discard the rest.
                ["DhcpServerLease"] = new[] { "rate-limit" },
                ["PppProfile"] = new[] { "rate-limit" },
                ["HotspotUserProfile"] = new[] { "rate-limit" },
                // 'limit' is count,time,burst and 'dst-limit' adds a mode — comma-separated, not a pair.
                // 'connection-rate' is a low-high RANGE ('0-100000', 7.24.4) and 'connection-limit' is
                // limit,netmask ('10,32') — neither an upload/download pair.
                ["FirewallFilter"] = new[] { "limit", "dst-limit", "connection-rate", "connection-limit" },
                ["FirewallRaw"] = new[] { "limit", "dst-limit" },
                ["FirewallMangle"] = new[] { "limit", "dst-limit", "connection-rate", "connection-limit" },
                ["FirewallNat"] = new[] { "limit", "dst-limit", "connection-rate", "connection-limit" },
                // The IPv6 firewall takes the IPv4 firewall's matchers in the same spelling.
                ["Ipv6FirewallFilter"] = new[] { "limit", "dst-limit", "connection-rate", "connection-limit" },
                ["Ipv6FirewallRaw"] = new[] { "limit", "dst-limit" },
                ["Ipv6FirewallMangle"] = new[] { "limit", "dst-limit", "connection-rate", "connection-limit" },
                ["Ipv6FirewallNat"] = new[] { "limit", "dst-limit", "connection-rate", "connection-limit" },
                // A DHCPv6 binding's rate-limit is the DHCPv4 lease's packed six-value string.
                ["Ipv6DhcpServerBinding"] = new[] { "rate-limit" },
                // One direction's current rate each, not a pair: the connection table has one field per direction.
                ["Ipv6FirewallConnection"] = new[] { "orig-rate", "repl-rate" },
                // One device's current rate per direction, two fields, as the connection table.
                ["IpKidControlDevice"] = new[] { "rate-down", "rate-up" },
                // A route count ('input.limit-process-routes'), a link speed and a script count or 'off'.
                ["BgpSession"] = new[] { "input.limit-process-routes" },
                ["Disk"] = new[] { "interface-speed" },
                ["MqttBroker"] = new[] { "parallel-scripts-limit" },

                // ── A duration, caught here only because its name contains 'limit' ─────────────────
                // trial-uptime-limit and HotspotUser.limit-uptime used to sit here too; both are now
                // TikDuration, so they are no longer string candidates and this list no longer needs to
                // excuse them. rate-limit stays: it is the packed six-value string above.
                ["HotspotServerProfile"] = new[] { "rate-limit" },

                // ── Link speeds and a bitmask ───────────────────────────────────────────────────────
                // EthernetMonitor.rate USED to be here and is now TikDataRate: measured '1Gbps', which the
                // type reads. It was never a pair — a link runs at one speed, not an upload one and a
                // download one — so it left this list by being typed as a scalar, not by becoming a pair.
                //
                // InterfaceEthernet.speed is the same 10Mbps|1Gbps spelling and stays a string, on a
                // difference that matters: monitor's rate is READ-ONLY, so TikDataRate.ToString() never
                // reaches the router, while speed is WRITTEN BACK — and RouterOS takes the unit spelling
                // there, not the plain number ToString() would send. 'sfp-rate-select' is high|low, an enum.
                ["InterfaceEthernet"] = new[] { "speed", "sfp-rate-select" },
                // IpSettings icmp-rate-mask USED to be here: the hex mask '0x1818' is a TikHexNumber now.
            };

        /// <summary>
        /// The backlog: real paired rate fields still declared <c>string?</c>. <b>Delete a line when you
        /// convert its field.</b> Nothing may be added.
        /// </summary>
        private static readonly Dictionary<string, string[]> PendingTikRatePair =
            new Dictionary<string, string[]>
            {
                // EMPTY, and the ratchet below keeps it that way. The three entries that used to sit here —
                // InterfaceEthernet.bandwidth, QueueSimple.rate and QueueSimple.packet-rate — were all
                // blocked on the same two gaps in TikDataRate, and both are closed:
                //
                //   * the 'bps' unit. Measured on RouterOS 7.24, a raw ':put [/queue simple print stats
                //     as-value]' over Telnet answers rate=0bps/0bps where the API answers rate=0/0, and
                //     '/interface/ethernet monitor' answers rate=1Gbps. The type reads both, so the two
                //     transports' answers now compare equal instead of reaching the caller unreconciled.
                //   * words. '/interface/ethernet bandwidth' defaults to 'unlimited/unlimited', and
                //     TikDataRate keeps a word it cannot read as a Token the way TikDuration keeps 'none'.
                //
                // That second one is what makes the conversions safe rather than merely possible. The old
                // objection was that an unrecognised spelling threw a FormatException that failed the load
                // of the WHOLE entity — so a field whose non-zero form had never been read (packet-rate: no
                // traffic can be pushed through a queue on the lab CHR) was too expensive to guess at. A
                // spelling the type does not recognise is now a Token: the property degrades, the entity
                // loads, and the value survives verbatim for the caller to look at.
            };

        // A wire name is a candidate when one of its hyphen- or dot-separated tokens is one of these.
        // Deliberately wide: the point of the exercise is that the name proves nothing, so everything the
        // name could implicate gets classified by hand rather than filtered away by a cleverer pattern.
        private static readonly string[] RateTokens =
            { "rate", "rates", "limit", "bandwidth", "speed", "throughput" };

        private static IEnumerable<(Type Entity, PropertyInfo Property, TikPropertyAttribute Attribute)> Properties()
            => typeof(tik4net.Objects.Ip.IpAddress).Assembly
                .GetTypes()
                .Where(t => t.GetCustomAttribute<TikEntityAttribute>() != null)
                .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Select(p => (Entity: t, Property: p, Attribute: p.GetCustomAttribute<TikPropertyAttribute>()!))
                    .Where(x => x.Attribute != null));

        private static bool IsCandidateName(string wireName)
            => wireName.Split('-', '.').Any(token => RateTokens.Contains(token));

        private static bool Listed(Dictionary<string, string[]> list, Type entity, string wireName)
            => list.TryGetValue(entity.Name, out var names) && names.Contains(wireName);

        // ── The ratchet ───────────────────────────────────────────────────────

        [TestMethod]
        public void ANewPairedRateFieldIsTikRatePairAndNotString()
        {
            var offenders = Properties()
                .Where(x => MappedPropertyType.Of(x.Property) == typeof(string))
                .Where(x => IsCandidateName(x.Attribute.FieldName))
                .Where(x => !Listed(NotRatePairs, x.Entity, x.Attribute.FieldName))
                .Where(x => !Listed(PendingTikRatePair, x.Entity, x.Attribute.FieldName))
                .Select(x => $"{x.Entity.Name}.{x.Property.Name} (\"{x.Attribute.FieldName}\")")
                .OrderBy(s => s)
                .ToList();

            Assert.AreEqual(0, offenders.Count,
                "these fields have a rate-sounding name and are declared 'string?'. If the router writes one "
                + "as an upload/download pair of magnitudes, declare it 'TikRatePair?' so it reads the same "
                + "over every transport. If it is anything else — a list of modulation rates, a link speed "
                + "with a 'Mbps' unit, a bitmask, several values packed into one string — add it to "
                + "NotRatePairs with the value the router reports (see ARCHITECTURE.md, 'Adding an entity'):"
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
        }

        [TestMethod]
        public void TheBacklogHasNoStaleEntries()
        {
            var stale = new List<string>();

            foreach (var kv in PendingTikRatePair)
                foreach (string wire in kv.Value)
                {
                    var match = Properties().FirstOrDefault(
                        x => x.Entity.Name == kv.Key && x.Attribute.FieldName == wire);

                    if (match.Property == null)
                        stale.Add($"{kv.Key}.\"{wire}\" — no such mapped field any more");
                    else if (MappedPropertyType.Of(match.Property) != typeof(string))
                        stale.Add($"{kv.Key}.{match.Property.Name} — now {MappedPropertyType.Of(match.Property).Name}, "
                                  + "delete it from PendingTikRatePair");
                }

            Assert.AreEqual(0, stale.Count,
                "PendingTikRatePair is the remaining backlog and nothing else:" + Environment.NewLine
                + string.Join(Environment.NewLine, stale));
        }

        [TestMethod]
        public void TheNotRatePairListHasNoStaleEntries()
        {
            // Both directions, as with the durations: an entry naming a field that no longer exists, and an
            // entry naming one that has since been typed. Either way the list has stopped describing the
            // code, and would go on excusing the next field that happens to share the name.
            var stale = new List<string>();

            foreach (var kv in NotRatePairs)
                foreach (string wire in kv.Value)
                {
                    var match = Properties().FirstOrDefault(
                        x => x.Entity.Name == kv.Key && x.Attribute.FieldName == wire);

                    if (match.Property == null)
                        stale.Add($"{kv.Key}.\"{wire}\" — no such mapped field any more");
                    else if (MappedPropertyType.Of(match.Property) != typeof(string))
                        stale.Add($"{kv.Key}.{match.Property.Name} — now {MappedPropertyType.Of(match.Property).Name}, "
                                  + "so it is not an exception to the rule any more");
                }

            Assert.AreEqual(0, stale.Count, string.Join(Environment.NewLine, stale));
        }

        [TestMethod]
        public void TheFieldsAlreadyTypedStayTyped()
        {
            // The converted set is small enough to name, so name it: a silent revert to string would
            // otherwise show up only as one more tolerated line on a backlog.
            var expected = new[]
            {
                ("QueueSimple", "limit-at"), ("QueueSimple", "max-limit"),
                ("QueueSimple", "burst-limit"), ("QueueSimple", "burst-threshold"),
            };

            var wrong = expected
                .Select(e => (Entity: e.Item1, Wire: e.Item2, Match: Properties().FirstOrDefault(
                    x => x.Entity.Name == e.Item1 && x.Attribute.FieldName == e.Item2)))
                .Where(x => x.Match.Property == null
                            || MappedPropertyType.Of(x.Match.Property) != typeof(TikRatePair?))
                .Select(x => $"{x.Entity}.\"{x.Wire}\" is "
                             + (x.Match.Property == null
                                 ? "no longer mapped"
                                 : "declared " + MappedPropertyType.Of(x.Match.Property).Name))
                .ToList();

            Assert.AreEqual(0, wrong.Count,
                "these are paired rate fields and must stay TikRatePair?:" + Environment.NewLine
                + string.Join(Environment.NewLine, wrong));
        }

        [TestMethod]
        public void TheBacklogIsSmallerThanItWas()
        {
            // Zero. It started at 3 out of 46 candidates — the classification work happened before the list
            // was written rather than after — and all three were blocked on the same two gaps in
            // TikDataRate, which are now closed. At zero this is no longer a ratchet but a rule: a new
            // string-typed paired rate has nowhere to be excused to, and the test above fails outright.
            const int WhenThisTestWasWritten = 0;

            int pending = PendingTikRatePair.Sum(kv => kv.Value.Length);
            Assert.IsTrue(pending <= WhenThisTestWasWritten,
                $"the string rate-pair backlog grew from {WhenThisTestWasWritten} to {pending}");
        }
    }
}
