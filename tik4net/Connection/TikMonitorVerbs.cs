using System;
using System.Collections.Generic;

namespace tik4net.Connection
{
    /// <summary>
    /// The RouterOS verbs that name a <b>monitor command</b> — one whose parameters are its own INPUTS
    /// (<c>/ping address=…</c>, <c>/interface monitor-traffic interface=…</c>) rather than a filter over a
    /// table, and which produces readings rather than records.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Transport-neutral on purpose. Every transport has to answer the same question — "is this a monitor?" —
    /// and each was answering it its own way: the CLI builder by falling through to <c>print</c>, REST by not
    /// having the name on any verb list, and the native transport by asking whether the resolved M2 window
    /// happens to be a <c>query</c> window. That last one is what makes a shared list necessary rather than
    /// merely tidy: <c>/interface</c> resolves to an autorefresh window too, so "the window is a monitor" is
    /// true for an ordinary interface listing as well, and keying on it sent every <c>LoadAll</c> of that
    /// table down the monitor path (caught by the full native suite, not by the monitor tests).
    /// </para>
    /// <para>
    /// The list is deliberately explicit rather than "anything that is not <c>print</c>": the two shapes
    /// disagree about what a parameter MEANS, and guessing wrong is silent in both directions.
    /// Transports may narrow it — a CLI connection excludes <c>torch</c>, which has no working one-shot
    /// terminal form — but none may widen it.
    /// </para>
    /// </remarks>
    internal static class TikMonitorVerbs
    {
        private static readonly HashSet<string> Verbs =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "ping",
                "traceroute",
                "monitor",           // /interface/ethernet/monitor, /interface/pppoe-client/monitor, …
                "monitor-traffic",
                "torch",
                "profile",           // /tool/profile — see the note below about the table menus of that name
                "discover",          // /tool/romon/discover — a neighbour scan that runs until its duration ends
            };

        // NOTE on 'profile': several TABLES are also called that (/ppp/profile, /ip/hotspot/profile,
        // /ip/ipsec/profile). They never collide, because a table read arrives with its own verb —
        // '/ppp/profile/print', whose last segment is 'print'. A verb-less '/ppp/profile' would be
        // misread as the monitor, but that form does not reach the router intact on any transport today
        // (over CLI it becomes ':put [/ppp profile as-value]' → "bad command name as-value"), so the
        // collision costs one error message rather than a wrong answer. Worth remembering before adding
        // an implicit-print fallback for verb-less paths.

        // Monitors that END BY THEMSELVES once their count is reached, as opposed to torch, profile and
        // monitor-traffic, which run until someone stops them whatever they are given. Without a count RouterOS 7
        // runs /ping and /tool/traceroute until they are stopped too (ping prints a row per echo, traceroute repaints
        // its hop table every round; measured 2026-12-12), so "self-terminating" holds once a count is on the
        // command: a transport that cannot carry an open-ended stream adds one (SnapshotBound), or refuses a countless
        // ping (StreamsWithoutBound).
        private static readonly HashSet<string> SelfTerminatingVerbs =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ping", "traceroute" };

        // The verbs whose unbounded form is still one row per reading, until stopped: a countless /ping. Traceroute
        // is not one — each of its rounds repeats the whole hop table — so it keeps its bound.
        private static readonly HashSet<string> StreamsWithoutBoundVerbs =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ping" };

        /// <summary>True when <paramref name="verb"/> names a monitor command.</summary>
        public static bool Contains(string verb) => verb != null && Verbs.Contains(verb);

        /// <summary>
        /// True when the command finishes on its own, so a synchronous read should wait for the router to say
        /// it is done rather than treating the first batch of readings as the whole answer.
        /// </summary>
        /// <remarks>
        /// The distinction is what a synchronous <c>ExecuteList</c> means for each shape. A self-terminating
        /// monitor's answer is everything it produces up to its own end — a traceroute to an unreachable
        /// address reports one hop in the first second and adds another every second after — whereas a
        /// continuous monitor never ends, so its answer can only be one reading. Getting this wrong is quiet:
        /// the native transport returned traceroute's FIRST hop and stopped, which is a plausible-looking
        /// answer to a caller who cannot see that four more hops were coming.
        /// </remarks>
        public static bool SelfTerminating(string verb) => verb != null && SelfTerminatingVerbs.Contains(verb);

        /// <summary>
        /// True when <paramref name="descriptor"/> runs <paramref name="verb"/> with no bound (<see cref="SnapshotBound"/>)
        /// and the verb's unbounded form is a stream of rows, one per reading, until it is stopped — a <c>/ping</c>
        /// without <c>count</c>. Such a monitor runs unbounded where the transport can stream it (the binary API, WinBox
        /// native, the CLI's interactive form) and is refused where it cannot (REST); it is never bounded to one reading
        /// behind the caller's back.
        /// </summary>
        public static bool StreamsWithoutBound(TikCommandDescriptor descriptor, string verb)
            => verb != null && StreamsWithoutBoundVerbs.Contains(verb) && !HasBound(descriptor, verb);

        /// <summary>
        /// True when <paramref name="descriptor"/> already carries the parameter that bounds <paramref name="verb"/>
        /// (<see cref="SnapshotBound"/>), in any parameter format: the read path spells it <c>?count</c>.
        /// </summary>
        public static bool HasBound(TikCommandDescriptor descriptor, string verb)
        {
            SnapshotBound(verb, out string name, out _);
            foreach (var p in descriptor.Parameters)
                if (string.Equals(TikParameterFormat.BareName(p.Name), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        // The parameter that bounds a monitor to one reading, per verb. 'once' is RouterOS's convention and
        // the default; the entries below are the verbs that reject it and want a count/duration instead —
        // each measured live, not guessed (see the CliMonitorVerbs remarks for the refusal messages).
        private static readonly Dictionary<string, KeyValuePair<string, string>> SnapshotBounds =
            new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                { "ping",       new KeyValuePair<string, string>("count",    "1") },
                { "traceroute", new KeyValuePair<string, string>("count",    "1") },
                { "profile",    new KeyValuePair<string, string>("duration", "1") },
                // torch takes duration like profile, but one second yields an EMPTY frame — measured on
                // 7.23.2 over REST, duration=1 answers "[]" in 1.5 s and duration=2 answers rows. The CLI's
                // freeze-frame driver hit the same floor from the other side (a frame needs two intervals).
                { "torch",      new KeyValuePair<string, string>("duration", "2") },
                // discover refuses 'once' ("bad parameter once", 7.24.4) and has the same two-second floor as
                // torch over the CLI: ':put [/tool romon discover duration=1 as-value]' prints nothing, and
                // duration=2 prints the neighbours. The API answers duration=1 with a row, but the bound is
                // shared, so it is the one every transport can use.
                { "discover",   new KeyValuePair<string, string>("duration", "2") },
            };

        /// <summary>
        /// The parameter that bounds <paramref name="verb"/> to a single reading, as a name/value pair
        /// (an empty <paramref name="value"/> means the parameter is a bare flag, e.g. <c>once</c>).
        /// </summary>
        /// <remarks>
        /// Transport-neutral because the FACT is: RouterOS runs a monitor until something stops it, so any
        /// transport that cannot consume an open-ended stream has to ask for one reading instead — and they
        /// all have to ask for the same thing. What differs is only the spelling: a terminal appends the
        /// token to the command line (<see cref="tik4net.Cli.CliMonitorVerbs.SnapshotModifier"/>), REST puts
        /// it in the JSON body, and native WinBox drops it entirely (its monitor window has no such input —
        /// it starts a cycle, reads it and cancels it).
        /// </remarks>
        public static void SnapshotBound(string verb, out string name, out string value)
        {
            if (verb != null && SnapshotBounds.TryGetValue(verb, out var bound))
            {
                name = bound.Key;
                value = bound.Value;
                return;
            }
            name = "once";
            value = string.Empty;
        }
    }
}
