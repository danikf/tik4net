// TransportPathMapAuditTest.cs — diagnostic: does the transport under test reach everything the binary
// API reaches, and does it come back with the SAME table?
//
// Every transport promises the same contract over a different wire, and each has its own way of getting a
// field wrong: WinBox-native resolves a path to an M2 handler and can answer with somebody else's records;
// the CLI family parses TEXT, where a column can be truncated, a value re-rendered or a field simply not
// printed; REST renders values its own way. None of that shows up in a normal suite run — a test that
// cannot reach a path skips, and a test that reads plausible rows passes.
//
// So this compares, per API path, what the binary API returns against what the transport under test
// returns: row count, the set of field names, and — on rows paired by .id — the VALUES of the fields both
// report, compared case-sensitively, and whether each such field is printed on the row at all. The values
// matter as much as the names: /system/logging read `topics` as the raw handle list "[1]" where the API says
// "info", and an audit that only counted field names called the path OK for a release.
//
// The transport is TIK4NET_AUDIT_TRANSPORT (default WinboxNative); the report is named after it, so runs
// against different transports do not overwrite each other. It writes next to the other catalog dumps
// (App.config catalogDumpDir). Run it after touching the alias tables, a codec or a CLI parser, after the
// .jg harvest, or on a new RouterOS version.
//
// It is [Ignore]d, and --filter will NOT run it: MSTest applies [Ignore] before the filter, so naming the
// test reports it skipped and the run passes green having measured nothing. Comment the attribute out, run,
// then put it back — or run it from Test Explorer.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using tik4net.Connection;
using tik4net.Objects;

namespace tik4net.integrationtests
{
    [TestClass]
    // Builds fixtures on the second port and sweeps interface-list members it cannot tell from other tests'.
    [TestLock(TestLockScope.Router)]
    [TestCategory(TestCategories.LegIndependent)]
    public class TransportPathMapAuditTest : LockedTestBase
    {
        // Paths whose `print` is not a plain table read, and would measure the harness rather than the map:
        // action/monitor windows that only produce rows inside a monitor cycle, and reads big enough to
        // dominate the run (the whole memory log, file contents).
        private static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "/log", "/ping", "/tool/ping", "/tool/torch", "/tool/profile", "/tool/traceroute",
            "/tool/bandwidth-test", "/tool/flood-ping", "/tool/ip-scan", "/tool/wol",
            "/interface/monitor-traffic", "/interface/ethernet/monitor", "/interface/pppoe-client/monitor",
            "/system/reboot", "/system/shutdown", "/system/reset-configuration", "/system/script/run",
        };

        // Paths that reach the RIGHT window but whose FIELD vocabulary still differs from the API's — a
        // decode-layer gap (label <-> api-name), not a path-map one. EMPTY, and meant to stay that way: an
        // entry here excuses a whole path's field set, so anything added must be a difference the router
        // itself imposes. The last occupant was /system/health, whose reason said state/state-after-reboot
        // were "API-only fields with no WinBox equivalent" — the router sends both at [24,14] 0x8/0x9 and
        // no .jg window names those keys, which is a gap in us, not in WinBox. A path that agrees
        // must leave this table in the same change; the stale check below enforces it.
        private static readonly Dictionary<string, string> KnownFieldGaps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
        };

        // Field names a non-native transport reports that the API does not print, each with why. Anything else
        // such a transport adds fails the audit. (WinBox native is not held to this: its GUI windows carry
        // hundreds of fields the API's print leaves out, so there the added names are reported and tallied.)
        private static readonly Dictionary<string, string> KnownAddedFields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["about"] = "the CLI prints the API's `.about` without its dot (7.24.4, /interface/vrrp and four more) — "
                        + "a CLI normalisation gap, not a field of its own",
        };

        // Paths WinBox genuinely does not expose as a readable window. The list is NOT kept here: it lives
        // in the library (WinboxHandlerMap.NoWinboxWindow), because the transport needs it too — a path with
        // no window raises an error saying so, instead of the "add a PathAlias" advice that fits a genuine
        // mapping gap. One table, so the runtime error and this test cannot drift apart.
        private static readonly IReadOnlyDictionary<string, string> NoWinboxWindow =
            tik4net.Winbox.WinboxHandlerMap.NoWinboxWindow;

        private static IEnumerable<string> EntityPaths()
        {
            var paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Type t in typeof(TikEntityAttribute).Assembly.GetTypes())
            {
                var ea = t.GetCustomAttribute<TikEntityAttribute>();
                if (ea == null || string.IsNullOrEmpty(ea.EntityPath)) continue;
                string p = ea.EntityPath.StartsWith("/") ? ea.EntityPath : "/" + ea.EntityPath;
                if (!Skip.Contains(p)) paths.Add(p);
            }
            return paths;
        }

        // Through TestBase's lab policy rather than a second copy of it: that is what knows a MAC transport
        // is addressed by routerMac and no host, and that the CHR's certificate has to be accepted for the
        // TLS ones. Both were reasons this audit could only ever have run against a plain-TCP transport.
        private static ITikConnection Open(TikConnectionType type) => TestBase.LabSetup(type).Create(type);

        /// <summary>
        /// The transport being held against the binary API, from <c>TIK4NET_AUDIT_TRANSPORT</c>.
        /// </summary>
        /// <remarks>
        /// An environment variable rather than the runsettings, because this class does not derive from
        /// <see cref="TestBase"/> — it owns both connections, and one of them is always the API baseline.
        /// The default keeps the transport this audit was written for.
        /// </remarks>
        private static TikConnectionType TransportUnderTest
        {
            get
            {
                string name = Environment.GetEnvironmentVariable("TIK4NET_AUDIT_TRANSPORT");
                if (string.IsNullOrEmpty(name)) return TikConnectionType.WinboxNative;
                foreach (TikConnectionType t in Enum.GetValues(typeof(TikConnectionType)))
                    if (string.Equals(t.ToString(), name.Trim(), StringComparison.OrdinalIgnoreCase)) return t;
                throw new InvalidOperationException("TIK4NET_AUDIT_TRANSPORT names no transport: " + name);
            }
        }

        /// <summary>A bare <c>HH:MM:SS</c>, the one duration spelling the API never uses.</summary>
        private static bool IsClockShaped(string v)
        {
            if (v == null || v.Length != 8 || v[2] != ':' || v[5] != ':') return false;
            for (int i = 0; i < 8; i++)
                if (i != 2 && i != 5 && (v[i] < '0' || v[i] > '9')) return false;
            return true;
        }

        /// <summary>Every transport that does not answer in the binary API's own spelling.</summary>
        /// <remarks>Declared BEFORE <see cref="GapAppliesTo"/>, which reads it: static field initialisers
        /// run in declaration order, so the other way round hands that dictionary a null array.</remarks>
        private static readonly TikConnectionType[] NonApiShaped =
        {
            TikConnectionType.Telnet, TikConnectionType.Ssh, TikConnectionType.MacTelnet,
            TikConnectionType.WinboxCli, TikConnectionType.WinboxCliMac,
            TikConnectionType.WinboxNative, TikConnectionType.WinboxNativeMac,
        };

        /// <summary>
        /// Gaps that are a property of SOME transports only, listed by the ones they apply to.
        /// </summary>
        /// <remarks>
        /// The staleness check above exists so an excuse that is no longer true has to be deleted. But a
        /// gap can be real on one transport and meaningless on another, and then "it agrees here" is not
        /// evidence the entry is stale — it is the entry not being about this transport. Both of these say
        /// so in their own reason text: <c>fib</c> is "api/rest spell a presence flag as an empty value,
        /// native and the CLI as 'true'", so over REST there is nothing to excuse, and <c>system-offset</c>
        /// is about what the wire carries below the API's precision.
        /// <para>Absent from this table means "applies everywhere", which is the normal case — only a gap
        /// whose reason names particular transports belongs here.</para>
        /// </remarks>
        private static readonly Dictionary<string, TikConnectionType[]> GapAppliesTo =
            new Dictionary<string, TikConnectionType[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["/routing/table fib"] = NonApiShaped,
                ["/interface type"] = new[] { TikConnectionType.WinboxNative, TikConnectionType.WinboxNativeMac },
                ["/system/ntp/client system-offset"] = NonApiShaped,
            };

        private static bool GapApplies(string key, TikConnectionType probe)
        {
            TikConnectionType[] only;
            if (!GapAppliesTo.TryGetValue(key, out only)) return true;
            foreach (TikConnectionType t in only)
                if (t == probe) return true;
            return false;
        }

        private static bool IsNative(TikConnectionType t)
            => t == TikConnectionType.WinboxNative || t == TikConnectionType.WinboxNativeMac;

        /// <summary>What one path read as, on one transport.</summary>
        private sealed class Reading
        {
            public int RowCount = -1;
            public HashSet<string> FieldNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>row <c>.id</c> → field → value, for the value comparison. Rows without an
            /// <c>.id</c> (a singleton) are keyed by their ordinal.</summary>
            public Dictionary<string, Dictionary<string, string>> Rows =
                new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            public string Error;
        }

        /// <summary>
        /// Reads a path, asking for <c>detail</c> and falling back to a plain print when the router will
        /// not take the word.
        /// </summary>
        /// <remarks>
        /// A CLI read without <c>detail</c> returns the SUMMARY columns only — `/interface` comes back with
        /// no default-name, no mtu, no byte counters — so a plain print made the CLI look like it was
        /// missing a fifth of the API's vocabulary when it had simply been asked a narrower question. But
        /// <c>detail</c> is not universally accepted either: sent to the binary API it is a word the router
        /// sees, and 31 of the audited menus refuse it outright, which turned those paths into
        /// ROUTER-N/A and measured nothing at all.
        /// <para>So it is attempted and retried without, per path per transport, rather than decided from a
        /// list of which transports or which menus take it. The retry costs one refused call on the paths
        /// that do not, and it cannot silently under-ask: the fallback happens only after the router has
        /// said no.</para>
        /// </remarks>
        /// <summary>
        /// Paths whose entity declares at least one <c>IsFreeText</c> property.
        /// </summary>
        /// <remarks>
        /// Read from the entity attributes rather than listed here, so this cannot fall behind the entities
        /// it describes: marking a property is the whole declaration.
        /// <para>The audit reads through low-level commands, which is deliberate — it is comparing what the
        /// TRANSPORTS return, not what the mapper makes of it. But the free-text marker is not a mapper
        /// convenience; it changes the request the library sends, to <c>:put [:serialize to=json […]]</c>,
        /// because as-value has no escaping and a value containing a newline or a <c>;</c> splits into what
        /// the parser reads as further fields. Reading these paths without it measured a request the
        /// library never makes, and reported the shredding as a transport difference.</para>
        /// </remarks>
        private static readonly HashSet<string> FreeTextPaths = BuildFreeTextPaths();

        private static HashSet<string> BuildFreeTextPaths()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Type t in typeof(TikEntityAttribute).Assembly.GetTypes())
            {
                var ea = t.GetCustomAttribute<TikEntityAttribute>();
                if (ea == null || string.IsNullOrEmpty(ea.EntityPath)) continue;
                // The library's own answer, not a re-reading of the attributes: `comment` counts as free
                // text by RULE rather than by declaration (see TikEntityPropertyAccessor), and an audit
                // that re-derived the set from attributes alone would quietly disagree with the mapper it
                // is supposed to be measuring.
                bool anyFreeText;
                try
                {
                    var meta = typeof(TikEntityMetadataCache).GetMethod("GetMetadata")
                                   .MakeGenericMethod(t).Invoke(null, null);
                    anyFreeText = ((TikEntityMetadata)meta).HasFreeTextProperties;
                }
                catch (Exception) { continue; }   // not a loadable entity; EntityPaths skips it too
                if (anyFreeText)
                    set.Add(ea.EntityPath.StartsWith("/") ? ea.EntityPath : "/" + ea.EntityPath);
            }
            return set;
        }

        /// <summary>
        /// Per path, the field names its entity declares WRITABLE — configuration, which holds still between
        /// two reads and is therefore always value-compared (see <see cref="IsVolatile"/>).
        /// </summary>
        /// <remarks>Read through the mapper's metadata, like <see cref="FreeTextPaths"/>, so it cannot fall
        /// behind the entities: a property made read-only leaves the set by the same declaration.</remarks>
        private static readonly Dictionary<string, HashSet<string>> WritableFieldsByPath = BuildWritableFieldsByPath();

        private static Dictionary<string, HashSet<string>> BuildWritableFieldsByPath()
        {
            var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (Type t in typeof(TikEntityAttribute).Assembly.GetTypes())
            {
                var ea = t.GetCustomAttribute<TikEntityAttribute>();
                if (ea == null || string.IsNullOrEmpty(ea.EntityPath)) continue;
                TikEntityMetadata meta;
                try
                {
                    meta = (TikEntityMetadata)typeof(TikEntityMetadataCache).GetMethod("GetMetadata")
                               .MakeGenericMethod(t).Invoke(null, null);
                }
                catch (Exception) { continue; }   // not a loadable entity; EntityPaths skips it too
                string p = ea.EntityPath.StartsWith("/") ? ea.EntityPath : "/" + ea.EntityPath;
                if (!map.TryGetValue(p, out var set))
                    map[p] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in meta.Properties)
                    if (!prop.IsReadOnly) set.Add(prop.FieldName);
            }
            return map;
        }

        private static List<ITikReSentence> PrintRows(ITikConnection conn, string path)
        {
            // A free-text menu is read through ':serialize' on the CLI transports, as its entity's load is; the hint
            // goes beside the command (the binary API's command carries none and needs none).
            bool serialize = FreeTextPaths.Contains(path);
            try
            {
                return Hinted(conn.CreateCommand(path + "/print",
                    conn.CreateParameter("detail", "", TikCommandParameterFormat.NameValue)), serialize).ExecuteList().ToList();
            }
            catch (Exception)
            {
                return Hinted(conn.CreateCommand(path + "/print"), serialize).ExecuteList().ToList();
            }
        }

        private static ITikCommand Hinted(ITikCommand command, bool serialize)
        {
            if (serialize && command is ITikTransportHintsCommand carrier)
                carrier.Hints = TikTransportHints.None.WithSerializeRead();
            return command;
        }

        private static Reading Read(ITikConnection conn, string path)
        {
            var r = new Reading();
            try
            {
                var rows = PrintRows(conn, path);
                r.RowCount = rows.Count;
                for (int i = 0; i < rows.Count; i++)
                {
                    var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var w in rows[i].Words)
                        fields[w.Key] = w.Value;
                    // A name the API transport INVENTED rather than one the router used. RouterOS sends the
                    // same word twice on some rows (/certificate 'trusted', /ip/arp 'published',
                    // /interface/list 'dynamic', two ipsec fields), and ApiSentence keeps the second under
                    // base+2 so it is not lost. Counting that as a router field makes every other transport
                    // look one name short of the API - the audit comparing itself, exactly as it did with
                    // '.tag'. The rule that recognises them lives with the code that creates them.
                    foreach (var name in fields.Keys)
                        if (!tik4net.Api.ApiSentence.IsDuplicateWorkaroundName(name, fields.Keys))
                            r.FieldNames.Add(name);
                    string key = fields.TryGetValue(".id", out var id) && !string.IsNullOrEmpty(id)
                        ? id : "#" + i;
                    r.Rows[key] = fields;
                }
                return r;
            }
            catch (TikPathNotMappedException ex) { r.Error = "UNMAPPED: " + ex.Message; return r; }
            catch (Exception ex) { r.Error = ex.GetType().Name + ": " + ex.Message; return r; }
        }

        // Fields whose value legitimately differs between two reads taken seconds apart — counters, rates,
        // clocks, and the live status a monitor-ish window computes. Matched as substrings of the field
        // name, so 'rx-byte'/'tx-byte'/'fp-rx-byte' are all covered by "byte".
        private static readonly string[] VolatileFieldParts =
        {
            "byte", "packet", "bits-per-second", "rate", "count", "error", "drop", "uptime", "time",
            // 'expires-after' is a live countdown: once the age decoder landed, /ip/dhcp-client's read the
            // same value on both transports to within ONE SECOND — the gap between the two reads, not a
            // decode difference. It belongs with the counters rather than in the gap table.
            "expires-after",
            // 'entries' is /ip/firewall/connection/tracking's live connection count (total-entries,
            // total-ip4-entries): it moved by one BETWEEN the audit's two reads. Across the 154 audited
            // paths those two, and the substring itself, are the only fields carrying the word.
            "entries",
            "age", "last-", "active", "current", "usage", "free", "used", "load", "temperature", "voltage",
            "signal", "noise", "cpu", "memory", "sent", "received", "requests", "hits", "misses", "status",
        };

        /// <summary>
        /// Whether a field's value may move between the two reads, so that a difference means nothing.
        /// </summary>
        /// <remarks>
        /// The name parts above are a guess at what a counter is called, and a substring guesses wide:
        /// `time` also matches arp-timeout and lease-time, `rate` matches accounting, `age` matches manager,
        /// `count` matches country. 127 WRITABLE entity fields were never compared that way, and
        /// arp-timeout read '0s' on native against the API's 'auto' under a green audit. A field the path's
        /// own entity declares writable is configuration — it holds still — so it is always compared.
        /// </remarks>
        private static bool IsVolatile(string path, string field)
        {
            if (WritableFieldsByPath.TryGetValue(path, out var writable) && writable.Contains(field)) return false;
            foreach (string part in VolatileFieldParts)
                if (field.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>
        /// Whether two values are both a clock TIME (<c>HH:MM:SS</c>) and at most a few seconds apart — the
        /// gap between the audit's two reads of a running clock, not a decode difference.
        /// </summary>
        /// <remarks>
        /// <c>/system/clock</c> <c>time</c> is writable, so <see cref="IsVolatile"/> compares it, and it still
        /// ticks: over a MAC transport the two reads land a second apart. A tolerance rather than an excuse,
        /// so a CLI read that spells the time as a duration (<c>1h54s</c>) still fails.
        /// </remarks>
        private static bool AreTheSameTickingClock(string apiValue, string probeValue)
        {
            const string clock = @"hh\:mm\:ss";
            if (!TimeSpan.TryParseExact(apiValue ?? "", clock, System.Globalization.CultureInfo.InvariantCulture, out var a)
                || !TimeSpan.TryParseExact(probeValue ?? "", clock, System.Globalization.CultureInfo.InvariantCulture, out var p))
                return false;
            double gap = Math.Abs((p - a).TotalSeconds);
            return Math.Min(gap, 86400 - gap) <= 5;   // across midnight too
        }

        /// <summary>
        /// The individual FIELDS whose values the two transports are not required to agree on, with the
        /// reason for each. Everything else is compared.
        /// </summary>
        /// <remarks>
        /// <para>Per field, not per path, so a path carrying one excused field still has every OTHER field
        /// of every row compared — a path-level pardon excused a whole table for one known difference, and
        /// a new disagreement anywhere on that path went unreported. An entry whose field turns out to
        /// AGREE fails the run and must be deleted (see the stale check), so this list cannot quietly
        /// outlive what it describes.</para>
        /// <para>This is no longer a list of missing decoders. Every decode class the first value-comparing
        /// run turned up — interval/duration, raw MAC, zero-spelled-as-a-word sentinels, the empty list, set
        /// order, date/epoch, the <c>age</c> uptime clock, the wire-type key collision, the union/tuple
        /// element, the <c>multibits</c> bitmask, an <c>enm</c>'s <c>postfix</c>, the address:port pair —
        /// has been closed, and so have the four items that were recorded here as differences with a
        /// reason and turned out to be client defects (<c>fib</c>, <c>auto-negotiation</c>,
        /// <c>/ip/route</c>, the wireless sniffer).</para>
        /// <para>What remains are differences neither side can remove.</para>
        /// </remarks>
        private static readonly Dictionary<string, Dictionary<string, string>> ValueComparisonExceptions =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["/routing/table"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // The same fact spelled two ways, and neither spelling is wrong. RouterOS stores `fib` as a
                // valueless PRESENCE flag: the binary API and REST answer `fib=` (word present, value empty)
                // for a table that has it and omit the word for one that does not, while the CLI transports
                // and native answer `fib=true`. This audit compares RAW WORDS, so '' and 'true' differ here
                // for good. The O/R mapper does not: RoutingTable.Fib is declared IsPresenceFlag and reads
                // the empty value as true, which is what closed the fib difference — before that it read false
                // on api and rest whatever the router said.
                ["fib"] = "api/rest spell a set presence flag as an empty value, native and the CLI as 'true'",
            },
            ["/routing/bgp/session"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // The same presence flag as fib: `ebgp=` over the API for an external session, `ebgp=true` over the
                // CLI and native (7.25.3). BgpSession.Ebgp is declared IsPresenceFlag and reads true on every transport.
                ["ebgp"] = "api/rest spell a set presence flag as an empty value, native and the CLI as 'true'",
            },
            ["/interface"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // WinBox native only. The type NAME rides at 0x1001E, and on an ENSLAVED interface (a bridge or
                // bond port — the audit's own fixture makes the second interface one) that key carries its
                // master's numeric id instead, so the row has no type (see the 'type' synthetic in
                // WinboxFieldResolver). The row still has type-id; the .jg declares 'Type' as an `objtype`, which
                // webfig names from the type id through the subtype windows — not implemented yet.
                ["type"] = "native: an enslaved interface's type-name key holds its master's id, and its type id is named only by a peer row of the same type — the fixture's bonding slave is the one EoIP tunnel",
            },
            ["/system/ntp/client"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // Precision the wire does not carry. The offset rides as a plain signed integer of
                // milliseconds (0x67, measured on 7.24: u32 4294967280 = -16) where the API reports
                // thousandths, so native can only ever be the API's value with the fraction cut off —
                // and cut off, not rounded: a live pair read seconds apart was api 59.819 / native 59.
                //
                // Truncating before comparing would therefore be exact... until an NTP poll lands between
                // the two reads. The value does not drift continuously, it STEPS per poll, by tens of
                // milliseconds (one session: -22.362, -19.434, -16.395, +59.819, each held constant across
                // repeated reads in between). No tolerance survives that, so the field is excused rather
                // than compared cleverly.
                ["system-offset"] = "integer milliseconds on the wire vs thousandths over the API, and it steps per NTP poll",
            },
            // The DNS cache is not a configuration table: its rows appear and expire while the audit runs,
            // and `ttl` is a live countdown, so the two transports read it a moment apart and differ by the
            // moment. Excusing the field, not the path — every other name on it is still compared.
            ["/ip/dns/cache"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ttl"] = "a live countdown; the two transports read it at different instants",
            },
            ["/ip/dns/cache/all"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ttl"] = "a live countdown; the two transports read it at different instants",
            },
        };

        /// <summary>
        /// Paths whose ROW COUNT moves on its own, so the two transports can read different numbers of rows
        /// without either being wrong. The names are still compared, and so are the values of every row the
        /// two share.
        /// </summary>
        /// <remarks>
        /// Only the DNS cache so far, and it earned it: a run reported one row against two, and the same
        /// pair read by hand a minute later agreed on three — entries expire and arrive between the two
        /// reads. Excusing the COUNT is not excusing the path; a wrong window would still show up as a
        /// different field vocabulary, and a wrong value on a shared row still fails.
        /// </remarks>
        private static readonly Dictionary<string, string> VolatileRowCounts =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["/ip/dns/cache"]     = "cache entries expire and arrive between the two reads",
                ["/ip/dns/cache/all"] = "cache entries expire and arrive between the two reads",
                ["/ip/firewall/connection"] = "connections come and go between the two reads",
            };

        /// <summary>The fields excused on <paramref name="path"/>, or null when none are.</summary>
        private static Dictionary<string, string> ExceptionsFor(string path)
            => ValueComparisonExceptions.TryGetValue(path, out var e) ? e : null;

        /// <summary>
        /// Per shared, non-volatile field: the values the two transports gave for the same row, when they
        /// disagree. One entry per FIELD (not per row), naming a sample, so a wide table reports the field
        /// once rather than once per record.
        /// </summary>
        /// <remarks>
        /// Only rows both transports returned under the same <c>.id</c> are compared. A row native returned
        /// and the API did not is a ROW-count disagreement, already reported above; pairing by ordinal
        /// instead would line up unrelated records and invent differences.
        /// </remarks>
        private static List<string> CompareValues(Reading api, Reading probe, string path,
            out List<string> excusedButAgreeing, out int pairedRows)
        {
            pairedRows = 0;
            var diffs = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var excused = ExceptionsFor(path);
            // An excused field is watched, not ignored: a field that AGREES on every row it was compared on
            // no longer needs its exception, and the run fails until the entry is deleted. Recorded here
            // rather than inferred later, because only this loop knows the field was actually present on
            // both sides — a field nobody read agrees vacuously.
            var agreeing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var disagreeing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var kv in api.Rows)
            {
                if (!probe.Rows.TryGetValue(kv.Key, out var probeRow)) continue;
                pairedRows++;

                // A field one side prints on this row and the other leaves out. Only for names BOTH transports
                // print somewhere on the path — the names only one of them has are the name check's business
                // (native adds hundreds by design). Within that set, a word on one side and none on the other is
                // a difference a caller sees: an entity reads "Present" on one transport and "Absent" on the other.
                // The value loop below skipped every such field, so the audit never reported one — WinBox native's
                // passthrough on a mangle rule with no action, or a WireGuard key read as its interface's MAC.
                foreach (string name in api.FieldNames.Where(probe.FieldNames.Contains))
                {
                    if (IsNotARouterField(name) || IsVolatile(path, name)) continue;
                    bool onApi = kv.Value.TryGetValue(name, out string av);
                    bool onProbe = probeRow.TryGetValue(name, out string pv);
                    // An excused field one side leaves out still disagrees: the value loop below only sees rows
                    // where both print it, so without this the enslaved interface whose native row has no type
                    // made /interface type look fixed and failed the run as a stale exception.
                    if (excused != null && excused.ContainsKey(name))
                    {
                        if (onApi != onProbe) disagreeing.Add(name);
                        continue;
                    }
                    if (onApi == onProbe || !seen.Add(name)) continue;
                    diffs.Add($"{name} [{kv.Key}]: api={(onApi ? "'" + Trim(av) + "'" : "(absent)")} "
                              + $"probe={(onProbe ? "'" + Trim(pv) + "'" : "(absent)")}");
                }

                foreach (var f in kv.Value)
                {
                    // '.tag' is the API sentence's sequence number — something OUR api layer stamps on,
                    // not a field the router sent, and it counts up per connection. It only becomes
                    // visible here when the PROBE is api-shaped too (ApiSsl), where the two connections
                    // are simply at different points in their own numbering: the first ApiSsl run
                    // reported 126 of 155 paths as VALUE-DIFF, every one of them '.tag'. The audit was
                    // comparing itself.
                    if (IsNotARouterField(f.Key) || IsVolatile(path, f.Key)) continue;
                    if (!probeRow.TryGetValue(f.Key, out string probeValue)) continue;
                    // Case-sensitive: a transport that spells a value in another case is not reading what the
                    // router printed, and on a TikField property the word is written back as read. Native read
                    // subject-alt-name 'ip:' where the API says 'IP:' and traffic-flow cache-entries '1m' for
                    // '1M' under a green audit that compared ignoring case.
                    bool agrees = string.Equals(f.Value ?? "", probeValue ?? "", StringComparison.Ordinal)
                               || AreTheSameTickingClock(f.Value, probeValue)
                               || AreTheSameDate(f.Value, probeValue);
                    if (excused != null && excused.ContainsKey(f.Key))
                    {
                        (agrees ? agreeing : disagreeing).Add(f.Key);
                        continue;
                    }
                    if (agrees) continue;
                    if (!seen.Add(f.Key)) continue;
                    // Two long values that differ late would both print as the same first 37 characters, so the
                    // report starts them where they part (6.49.13's `advertise` list differed only at its end).
                    int from = DifferingFrom(f.Value, probeValue);
                    diffs.Add($"{f.Key} [{kv.Key}]: api='{Trim(f.Value, from)}' probe='{Trim(probeValue, from)}'");
                }
            }

            excusedButAgreeing = agreeing.Where(f => !disagreeing.Contains(f)).OrderBy(f => f).ToList();
            return diffs;
        }

        /// <summary>
        /// One date in the two spellings RouterOS uses — 6.x's API prints <c>oct/04/2026</c>, WinBox native renders the
        /// wire's epoch seconds as <c>2026-10-04</c>. The entities read both into the same <see cref="DateTime"/>
        /// (<see cref="TikDateTimeHelper"/>), so the spelling is not a disagreement; a different date still is.
        /// </summary>
        private static bool AreTheSameDate(string a, string b)
            => a != null && b != null && (a.Contains("/") != b.Contains("/"))
               && TikDateTimeHelper.TryFromTikDateTime(a, out DateTime da)
               && TikDateTimeHelper.TryFromTikDateTime(b, out DateTime db) && da == db;

        /// <summary>
        /// Words that are not the router's fields: the row key, the API sentence's own tag, and the API's cursor
        /// for an ordered list (see the name check in <see cref="AuditPathMapAgainstApi"/>).
        /// </summary>
        private static bool IsNotARouterField(string name)
            => name == TikSpecialProperties.Id || name == TikSpecialProperties.Tag || name == ".nextid";

        private static string Trim(string v, int from = 0)
        {
            if (v == null) return "";
            if (from > 0 && v.Length > 40) v = "..." + v.Substring(Math.Min(from, v.Length));
            return v.Length > 40 ? v.Substring(0, 37) + "..." : v;
        }

        // Where two values part, backed up to the start of the list member it falls in; 0 when they part early.
        private static int DifferingFrom(string a, string b)
        {
            if (a == null || b == null) return 0;
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            while (i > 0 && a[i - 1] != ',') i--;
            return i < 20 ? 0 : i;
        }

        /// <summary>
        /// For each field only the API reports, the field(s) only native reports that carry the SAME value
        /// on every row both transports returned - a proposed api-name/winbox-name pairing, found by moving
        /// the value rather than by matching the words.
        /// </summary>
        /// <remarks>
        /// <para>Naming what is missing is only half an answer: the fix for a missing name is an alias, and
        /// an alias may only exist once the pairing has been ESTABLISHED. This does that mechanically over
        /// whatever the two transports already read - the same evidence a hand-run probe produces, on every
        /// path at once.</para>
        /// <para>It cannot pair a field that is EMPTY on every row: two blanks agree vacuously, and so would
        /// every other blank field on the row. Those still need a value put into them by hand
        /// (<c>/user</c>'s <c>address</c> is one). And a proposal is a lead, never a licence - two fields can
        /// agree on the rows this router happens to have and still mean different things.</para>
        /// </remarks>
        private static Dictionary<string, List<string>> ProposePairings(
            Reading api, Reading probe, List<string> onlyApi, List<string> onlyProbe)
        {
            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (onlyApi.Count == 0 || onlyProbe.Count == 0) return result;

            var paired = api.Rows.Where(kv => probe.Rows.ContainsKey(kv.Key))
                                 .Select(kv => new { Api = kv.Value, Probe = probe.Rows[kv.Key] })
                                 .ToList();
            if (paired.Count == 0) return result;

            foreach (string af in onlyApi)
            {
                var candidates = new List<string>();
                foreach (string nf in onlyProbe)
                {
                    int compared = 0;
                    bool allAgree = true;
                    foreach (var row in paired)
                    {
                        if (!row.Api.TryGetValue(af, out string av) || string.IsNullOrEmpty(av)) continue;
                        if (!row.Probe.TryGetValue(nf, out string nv)) { allAgree = false; break; }
                        if (!string.Equals(av, nv, StringComparison.OrdinalIgnoreCase)) { allAgree = false; break; }
                        compared++;
                    }
                    if (allAgree && compared > 0) candidates.Add(nf);
                }
                if (candidates.Count > 0) result[af] = candidates;
            }
            return result;
        }

        /// <summary>Renders <see cref="ProposePairings"/> as <c>api-name?=winbox-name</c>, an ambiguous
        /// proposal showing every candidate.</summary>
        private static string FormatPairings(Dictionary<string, List<string>> pairings)
            => pairings.Count == 0 ? ""
             : "\tvalue matches: " + string.Join(", ",
                   pairings.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                           .Select(kv => kv.Key + "?=" + string.Join("|", kv.Value)));

        [Ignore("The full transport-vs-API audit: minutes long, seeds and removes 62 rows on the router. "
            + "Comment the attribute out to run it — --filter alone will not, see the file header.")]
        [TestMethod]
        public void AuditPathMapAgainstApi()
        {
            string dumpDir = Path.GetFullPath(Environment.ExpandEnvironmentVariables(
                LabConfig.Get("catalogDumpDir") ?? @".\.tik4net"));
            Directory.CreateDirectory(dumpDir);
            var probeType = TransportUnderTest;
            string probeName = probeType.ToString().ToLowerInvariant();
            string reportPath = Path.Combine(dumpDir, probeName + "-path-audit.txt");

            var report = new List<string>();
            var staleGaps = new List<string>();
            int unmapped = 0, mismatched = 0, agreed = 0, apiRefused = 0, known = 0, valueMismatched = 0, uncompared = 0;
            // The field-NAME shortfall across the paths that pass: the API's vocabulary against ours. Counted
            // separately because the pass/fail check is a half-threshold and cannot see it (see the OK line).
            int apiFieldSlots = 0, notReported = 0, probeOnlySlots = 0;
            var unexpectedAdded = new List<string>();
            // Fields whose API value is a bare HH:MM:SS. The API spells a DURATION in units ("15s", "1w"),
            // so a value in this shape is a clock TIME — and that is the one thing a CLI reader cannot tell
            // apart by looking, because as-value spells durations as HH:MM:SS too. Anything converting the
            // CLI's spelling back has to leave these alone, so the list is reported rather than assumed
            // short: if it ever grows, the conversion rule has to grow with it.
            var clockShaped = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            var fixtures = default(TransportAuditFixtures);
            var write = default(TransportWriteAudit);
            using (var api = Open(TikConnectionType.Api))
            {
            // Half the audited paths are empty on a stock router and are compared 0 rows against 0 rows —
            // an OK line that measured nothing. Put one row in each table that can be written without
            // hardware first, and take them away in the finally: residue on the router is a defect the
            // NEXT run inherits. The native connection is opened AFTER seeding, so its .jg catalog and
            // reference tables see the rows.
            fixtures = new TransportAuditFixtures(api);
            try
            {
            fixtures.SeedAll();
            ITikConnection probe = Open(probeType);
            try
            {
                foreach (string path in EntityPaths())
                {
                    var a = Read(api, path);
                    foreach (var row in a.Rows.Values)
                        foreach (var f in row)
                            if (IsClockShaped(f.Value)) clockShaped.Add(path + " " + f.Key);
                    var n = Read(probe, path);
                    // A read that killed the connection is that path's failure, not every later path's: MAC-Telnet
                    // died on CHR3's /file and the other 145 paths read "Connection is not open", which the report
                    // counted as 145 mismatches. Open a new one for the next path.
                    if (n.Error != null && !probe.IsOpened)
                    {
                        probe.Dispose();
                        probe = Open(probeType);
                    }

                    if (a.Error != null)
                    {
                        // The router itself refuses it (package not installed, path gone in this version) —
                        // nothing for the native map to be measured against.
                        apiRefused++;
                        report.Add($"ROUTER-N/A  {path}\tapi: {a.Error}");
                        continue;
                    }
                    if (n.Error != null)
                    {
                        if (IsNative(probeType) && n.Error.StartsWith("UNMAPPED")
                            && NoWinboxWindow.TryGetValue(path, out string reason))
                        {
                            known++;
                            report.Add($"NO-WINDOW  {path}\t{reason}");
                            continue;
                        }
                        if (n.Error.StartsWith("UNMAPPED")) unmapped++; else mismatched++;
                        report.Add($"{(n.Error.StartsWith("UNMAPPED") ? "UNMAPPED   " : "PROBE-ERR  ")}{path}"
                                   + $"\tapi rows={a.RowCount}\t{n.Error}");
                        continue;
                    }

                    // Field names are the strongest cheap signal that both transports read the SAME window:
                    // a wrong handler answers with a different vocabulary long before the row count matches.
                    // '.tag' is not a field the ROUTER has - it is the API sentence's own tag word, which
                    // tik4net puts there and only the API transport carries. Counting it made every one of
                    // the 61 field-bearing paths look one name short of the API.
                    a.FieldNames.Remove(TikSpecialProperties.Tag);
                    n.FieldNames.Remove(TikSpecialProperties.Tag);
                    // .nextid is the API's cursor for an ordered list (the first bridge port answers
                    // .nextid=*FFFFFFFF), not a property of the row; no other transport prints it.
                    a.FieldNames.Remove(".nextid");
                    n.FieldNames.Remove(".nextid");
                    var onlyApi = a.FieldNames.Where(f => !n.FieldNames.Contains(f)).OrderBy(f => f).ToList();
                    // The other direction matters as much: a field the transport under test ADDS is one the API
                    // never prints, and a caller reads it as if the router had said it. Two native regressions
                    // hid here — `unreachable=true` on routes, `api-login=true` on script jobs — because this
                    // audit counted only what the transport lacked. Listed per path and tallied, so a run
                    // compared with the previous one shows a new extra the way it shows a lost field.
                    var onlyProbeNames = n.FieldNames.Where(f => !a.FieldNames.Contains(f)).OrderBy(f => f).ToList();
                    var shared = a.FieldNames.Count(f => n.FieldNames.Contains(f));
                    apiFieldSlots += a.FieldNames.Count;
                    notReported += onlyApi.Count;
                    if (a.RowCount > 0) probeOnlySlots += onlyProbeNames.Count;
                    // WinBox native adds hundreds by design (the GUI window's own fields — interface counters,
                    // Contribution, Belongs To …), so there the list is a number to compare between runs. Every
                    // other transport prints the API's own table and should add nothing: a name it adds fails.
                    if (!IsNative(probeType) && a.RowCount > 0)
                        foreach (string f in onlyProbeNames)
                            if (!KnownAddedFields.ContainsKey(f)) unexpectedAdded.Add(path + " " + f);
                    bool rowsAgree = a.RowCount == n.RowCount || VolatileRowCounts.ContainsKey(path);
                    bool fieldsAgree = a.FieldNames.Count == 0 || shared * 2 >= a.FieldNames.Count;

                    if (!rowsAgree || !fieldsAgree)
                    {
                        if (KnownFieldGaps.TryGetValue(path, out string why))
                        {
                            known++;
                            report.Add($"KNOWN-GAP  {path}\tapi rows={a.RowCount} {probeName} rows={n.RowCount}"
                                       + $"\tshared fields={shared}/{a.FieldNames.Count}\t{why}");
                        }
                        else
                        {
                            mismatched++;
                            var onlyProbe = n.FieldNames.Where(f => !a.FieldNames.Contains(f)).OrderBy(f => f).ToList();
                            report.Add($"MISMATCH   {path}\tapi rows={a.RowCount} {probeName} rows={n.RowCount}"
                                       + $"\tshared fields={shared}/{a.FieldNames.Count}"
                                       + (onlyApi.Count > 0 ? "\tapi-only: " + string.Join(",", onlyApi.Take(12)) : "")
                                       + (onlyProbe.Count > 0 ? $"\t{probeName}-only: " + string.Join(",", onlyProbe.Take(12)) : "")
                                       + FormatPairings(ProposePairings(a, n, onlyApi, onlyProbe)));
                        }
                        continue;
                    }

                    // The right window, spelled right — which says nothing yet about what it SAYS. A field
                    // can carry a value RouterOS would never print and still count as shared above:
                    // /system/logging read `topics` as the raw handle list "[1]" where the API says "info",
                    // and this audit called the path OK for a release. So compare the values too, on rows
                    // paired by .id, over the fields both transports report.
                    var valueDiffs = CompareValues(a, n, path, out var excusedButAgreeing, out int pairedRows);

                    // A tally that only ever grows stops meaning anything. An excused field that now AGREES must leave
                    // the exception list in the same change, or the remaining reasons stop describing what is actually
                    // still broken. An excuse that is no longer needed must go — that is what this check is for. But a
                    // field excused for VOLATILITY is never "fixed": the DNS cache's ttl is a live
                    // countdown and two reads land in the same second often enough to look settled. Making
                    // the run fail on that would teach the next person to delete a true excuse.
                    foreach (string f in excusedButAgreeing)
                        if (!VolatileRowCounts.ContainsKey(path) && GapApplies(path + " " + f, probeType))
                            staleGaps.Add(path + " " + f);

                    if (valueDiffs.Count == 0)
                    {
                        agreed++;
                        // Same rule one level up: a path listed as a FIELD gap that now agrees on rows,
                        // names and values has no gap left to excuse.
                        if (KnownFieldGaps.ContainsKey(path)) staleGaps.Add(path + " (KnownFieldGaps)");
                        var excused = ExceptionsFor(path);
                        // A path can be OK and still report FEWER names than the API: the name check passes
                        // at half, so everything between half and all of the API's vocabulary is invisible
                        // in the OK/MISMATCH tally. Name them here - a field native does not report is a
                        // field a caller cannot read, whether or not it trips the threshold.
                        // Rows are paired by .id, so a path where the two transports spell .id
                        // differently pairs NOTHING and every value on it goes uncompared — an OK
                        // line that measured only names. Say so rather than let it read as agreement.
                        if (pairedRows == 0 && a.RowCount > 0) uncompared++;
                        report.Add($"OK         {path}	rows={a.RowCount}"
                                   + (VolatileRowCounts.TryGetValue(path, out string vwhy)
                                       ? $" ({probeName} {n.RowCount}; row count not compared: {vwhy})" : "")
                                   + (pairedRows == 0 && a.RowCount > 0
                                       ? "	VALUES UNCOMPARED (no row paired by .id)" : "")
                                   + $"	shared fields={shared}/{a.FieldNames.Count}"
                                   + (onlyApi.Count > 0 ? "\tapi-only: " + string.Join(",", onlyApi) : "")
                                   + (onlyProbeNames.Count > 0 && a.RowCount > 0
                                       ? $"\t{probeName}-only: " + string.Join(",", onlyProbeNames) : "")
                                   + FormatPairings(ProposePairings(a, n, onlyApi, onlyProbeNames))
                                   + (excused != null ? "\tnot compared: " + string.Join(", ", excused.Keys) : ""));
                    }
                    else
                    {
                        valueMismatched++;
                        report.Add($"VALUE-DIFF {path}\trows={a.RowCount}\t"
                                   + string.Join("; ", valueDiffs.Take(8))
                                   + (valueDiffs.Count > 8 ? $" (+{valueDiffs.Count - 8} more)" : ""));
                    }
                }

                // …and the other direction, on the rows this run created and will delete. Everything above
                // is a READ, so a mapping that names the wrong key is measured only where it misleads and
                // never where it does damage.
                write = new TransportWriteAudit(api, probe, probeName);
                write.Run(fixtures);
                write.RunAddsAndRemoves(fixtures);

                // The three verbs the CRUD probes above do not reach. Each has ONE implementation on the
                // native side and many correct answers, because each is translated into a field write whose
                // key and whose empty form are per window: enable/disable into ‹disabled›, unset into the
                // field default. VerbMatrixTest proves them per transport on one path; these ask the other
                // sixty tables the same question.
                write.RunToggles(fixtures);
                write.RunUnsets(fixtures);
                write.RunMoves(fixtures);
            }
            finally
            {
                probe.Dispose();
            }
            }
            finally
            {
                fixtures.Dispose();
            }
            }

            report.Add("");
            if (write != null)
            {
                foreach (var w in write.Results)
                    report.Add($"WRITE-{w.Outcome.ToString().ToUpperInvariant(),-12} {w.Path}	{w.Detail}");
                report.Add($"WRITES ok={write.Count(TransportWriteAudit.Outcome.Ok)}"
                           + $"  different={write.Count(TransportWriteAudit.Outcome.Different)}"
                           + $"  refused={write.Count(TransportWriteAudit.Outcome.Refused)}"
                           + $"  not-probeable={write.Count(TransportWriteAudit.Outcome.NotProbeable)}");
                report.Add("");
            }
            report.Add($"SEEDED {fixtures.SeededPaths.Count} paths that are empty on a stock router");
            foreach (string s2 in fixtures.Skipped) report.Add($"  seed-skipped {s2}");
            foreach (string s2 in fixtures.Leaked) report.Add($"  SEED NOT REMOVED {s2}");

            // The tallies go in the FILE as well as the console: the report is what gets read later (and
            // diffed against the last run), and a list of lines with no totals under it invites counting
            // them by hand.
            report.Add("");
            report.Add($"OK={agreed}  KNOWN-GAP={known}  MISMATCH={mismatched}  VALUE-DIFF={valueMismatched}  VALUES-UNCOMPARED={uncompared}"
                       + $"  UNMAPPED={unmapped}  ROUTER-N/A={apiRefused}");
            report.Add($"FIELD-NAMES not reported by {probeName}: {notReported}/{apiFieldSlots}"
                       + (apiFieldSlots > 0 ? $" ({notReported * 100 / apiFieldSlots}%)" : ""));
            report.Add($"FIELD-NAMES reported ONLY by {probeName} (paths with rows): {probeOnlySlots}");
            report.Add($"CLOCK-SHAPED api values ({clockShaped.Count}): " + string.Join(", ", clockShaped));
            File.WriteAllLines(reportPath, report);
            foreach (string line in report) Console.WriteLine(line);
            Console.WriteLine();
            Console.WriteLine($"OK={agreed}  KNOWN-GAP={known}  MISMATCH={mismatched}  VALUE-DIFF={valueMismatched}  VALUES-UNCOMPARED={uncompared}"
                              + $"  UNMAPPED={unmapped}  ROUTER-N/A={apiRefused}");
            // Not an assertion - a number to watch. The pass/fail checks above cannot see it, so without
            // this line the report reads green while a fifth of the API's field names go unreported.
            Console.WriteLine($"FIELD-NAMES not reported by {probeName}: {notReported}/{apiFieldSlots}"
                              + (apiFieldSlots > 0 ? $" ({notReported * 100 / apiFieldSlots}%)" : ""));
            Console.WriteLine($"FIELD-NAMES reported ONLY by {probeName} (paths with rows): {probeOnlySlots}");
            Console.WriteLine($"report: {reportPath}");

            Assert.AreEqual(0, unmapped, "paths the transport under test cannot address but the API can — see the report");
            Assert.AreEqual(0, mismatched, "paths where the transport under test disagrees with the API — see the report");
            Assert.AreEqual(0, valueMismatched,
                "paths that read the right window but decode a value the API spells differently — see the report");
            if (write != null)
            {
                Assert.AreEqual(0, write.Count(TransportWriteAudit.Outcome.Different),
                    "fields the transport under test writes differently from the API — see the report");
                Assert.AreEqual(0, write.Count(TransportWriteAudit.Outcome.Refused),
                    "fields the transport under test refused to write that the API wrote — see the report");
            }
            Assert.AreEqual(0, fixtures.Leaked.Count,
                "fixture rows this run could not remove — the router is holding residue: "
                + string.Join("; ", fixtures.Leaked));
            Assert.AreEqual(0, unexpectedAdded.Count,
                "fields the transport under test reports and the API does not print — a caller reads them as if the "
                + "router had said so: " + string.Join(", ", unexpectedAdded));
            Assert.AreEqual(0, staleGaps.Count,
                "these now agree with the API and must be removed from the table naming them: "
                + string.Join(", ", staleGaps));
        }
    }
}
