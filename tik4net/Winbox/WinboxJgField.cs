using System;
using System.Collections.Generic;

namespace tik4net.Winbox
{
    /// <summary>
    /// One PART of a <c>.jg</c> list element: either a value leaf (the key it rides under, its UI-semantic
    /// type and, for a <c>network</c>/<c>network6</c>, the sibling key carrying the mask or prefix length),
    /// or a <c>type:'union'</c> — one logical value with a per-family key, of which the element carries
    /// exactly one. See <see cref="WinboxJgField.ElementParts"/>.
    /// </summary>
    internal sealed class WinboxJgElementPart
    {
        internal int Key { get; }
        internal string UiType { get; }
        internal int MaskKey { get; }

        /// <summary>The part's <c>radix</c> — <c>16</c> means its digits are hexadecimal.</summary>
        internal int Radix { get; }

        /// <summary>
        /// For a <c>union</c> part, its members in <c>.jg</c> order; the element is rendered through the
        /// FIRST of them it actually carries, which is what webfig's <c>types.union.get</c> with
        /// <c>single:1</c> does. <c>null</c> for a value leaf.
        /// </summary>
        internal IReadOnlyList<WinboxJgElementPart>? Alternatives { get; }

        /// <summary>The part's own static enum map, when it is an <c>enm</c> — a certificate's
        /// subject-alt-name type is <c>{1:'IP',2:'DNS',3:'Email'}</c> and the API prints the WORD.</summary>
        internal IReadOnlyDictionary<int, string>? EnumMap { get; }

        /// <summary>
        /// The handler of the table a part's dropdown refers to, when it is a DYNAMIC <c>enm</c> — the same
        /// thing <see cref="WinboxJgField.RefHandler"/> is for a whole field. <c>/snmp</c>'s trap-interfaces
        /// is a list whose element is one such dropdown, and the API prints <c>ether1</c> where the element
        /// carries the interface's numeric id.
        /// </summary>
        internal WinboxHandler? RefHandler { get; }

        /// <summary>
        /// Every table the part's dropdown draws from, in order, when there is more than one (webfig's
        /// <c>enm.pair</c>); <c>null</c> for a single source, which <see cref="RefHandler"/> names. The
        /// <c>/ip/vrf</c> interfaces element is an interface or an interface list.
        /// </summary>
        internal IReadOnlyList<WinboxHandler>? RefHandlers { get; }

        /// <summary>Every table to try for a reference, in order: <see cref="RefHandlers"/>, or the single
        /// <see cref="RefHandler"/>; empty when the part is not a reference.</summary>
        internal IEnumerable<WinboxHandler> ReferenceTables
            => RefHandlers ?? (RefHandler != null ? new[] { RefHandler.Value } : Array.Empty<WinboxHandler>());

        /// <summary>The part is wrapped in a <c>type:'opt'</c>: a tuple value may leave it out (the BGP template's sub-AS).</summary>
        internal bool IsOptional { get; }

        /// <summary>The text of a <c>type:'prefix'</c> wrapper around the part (<c>'via '</c>), printed in front of it
        /// when the element carries it. Set only on <see cref="WinboxJgField.ElementStatusParts"/>.</summary>
        internal string? Prefix { get; }

        /// <summary>The leaf is declared <c>name:''</c>: it continues the labelled group before it (the 6.x route
        /// gateway's interfaces <c>U8</c> continue its <c>'via '</c>). Set only on status parts.</summary>
        internal bool Continues { get; }

        internal WinboxJgElementPart(int key, string uiType, int maskKey,
            IReadOnlyList<WinboxJgElementPart>? alternatives = null,
            IReadOnlyDictionary<int, string>? enumMap = null,
            WinboxHandler? refHandler = null, int radix = 0, string? prefix = null, bool continues = false,
            IReadOnlyList<WinboxHandler>? refHandlers = null, bool isOptional = false)
        {
            Key = key; UiType = uiType; MaskKey = maskKey; Alternatives = alternatives; EnumMap = enumMap;
            RefHandler = refHandler; Radix = radix; Prefix = prefix; Continues = continues; RefHandlers = refHandlers;
            IsOptional = isOptional;
        }
    }

    /// <summary>
    /// One field of a WinBox <c>.jg</c> catalog window: the numeric M2 key, its wire type, read-only flag,
    /// and the UI-semantic type that drives typed value encoding. Produced by <see cref="WinboxJgCatalog"/>
    /// and consumed by the field resolver to translate between API field names and M2 keys/values.
    /// </summary>
    internal sealed class WinboxJgField
    {
        /// <summary>API-ish field name normalized from the <c>.jg</c> label (lower-case, spaces→'-').</summary>
        internal string ApiName { get; }

        /// <summary>Numeric M2 field key (e.g. 0x10006 for Name).</summary>
        internal int Key { get; }

        /// <summary>The M2 type the <c>id</c>'s prefix letter names (<c>s</c> → string, <c>U</c> → u32[], …).</summary>
        internal M2Type WireType { get; }

        /// <summary>True when the <c>.jg</c> marks the field read-only (<c>ro:1</c>).</summary>
        internal bool ReadOnly { get; }

        /// <summary>
        /// For <c>type:'enm'</c> fields with a static value list (<c>values:{map:['off','on',…]}</c>),
        /// the numeric value → API-string map (index → label). <c>null</c> for non-enum fields.
        /// </summary>
        internal IReadOnlyDictionary<int, string>? EnumMap { get; }

        /// <summary>
        /// The <c>.jg</c> UI-semantic type (<c>type:</c>): e.g. <c>ipaddr</c>, <c>network</c>, <c>macaddr</c>,
        /// <c>addr</c>, <c>enm</c>, <c>number</c>, <c>bool</c>. Drives typed wire encoding/decoding — it is
        /// more specific than <see cref="WireType"/> (an <c>ipaddr</c> rides as a u32 but must pack the IP).
        /// </summary>
        internal string? UiType { get; }

        /// <summary>
        /// For <c>type:'network'</c> fields, the separate M2 key (<c>maskid</c>) that carries the netmask
        /// u32 alongside the address u32 in <see cref="Key"/>. <c>0</c> when not a network field.
        /// </summary>
        internal int MaskKey { get; }

        /// <summary>
        /// The two halves — (upload, download) — of a field the API prints as one <c>upload/download</c>
        /// pair, for the <see cref="WinboxFieldResolver.PairUiType"/> fields.
        /// </summary>
        /// <remarks>
        /// Both halves are kept, not just the second one, because each is formatted by its OWN typed field:
        /// the composite's own <see cref="UiType"/> is taken by the pairing, so it can no longer say what
        /// its values are. The halves of <c>bucket-size</c> are fixedpoints whose wire 100 is the API's 0.1
        /// — formatting either of them by anything but its own rules is wrong in a way that still looks
        /// like a number.
        /// </remarks>
        internal Tuple<WinboxJgField, WinboxJgField>? PairHalves { get; }

        /// <summary>
        /// For <c>type:'network'</c> fields marked <c>range:1</c> in the <c>.jg</c> (e.g. a hotspot
        /// IP-binding address), the <see cref="MaskKey"/> sibling is NOT a netmask but the range-END address:
        /// a single host has start==end (rendered as the bare address), a span renders as <c>start-end</c>.
        /// </summary>
        internal bool IsRange { get; }

        /// <summary>
        /// For <c>type:'enm'</c> reference fields (<c>values:{type:'dynamic',path:[…]}</c>), the handler of
        /// the referenced table — the value is resolved by matching a name against that table's records and
        /// sending the referenced object's <c>.id</c>. <c>null</c> for non-reference fields.
        /// </summary>
        internal WinboxHandler? RefHandler { get; }

        /// <summary>
        /// For <c>type:'addr'</c> fields, the <c>allow</c> mask that says which address FORMS the field accepts
        /// — <c>4</c> IPv4, <c>6</c> IPv6, <c>D</c> DNS name, <c>m</c> MAC, <c>R</c> route distinguisher,
        /// <c>/</c> prefix length, <c>i</c> interface suffix, <c>v</c> VRF suffix (e.g. <c>"46v%Dm"</c> on the
        /// Ping window's target). Each form rides at its OWN sub-key inside the compound, so the mask decides
        /// how a value is encoded, not merely whether it is valid. <c>null</c> for non-addr fields.
        /// </summary>
        internal string? Allow { get; }

        /// <summary>
        /// For fields wrapped in a WinBox <c>type:'opt'</c> container (an optional/toggleable field such as a
        /// firewall <c>connection-state</c> flag set), the <c>opt</c> bool key that must be set to 1 on the wire
        /// to mark the option present. <c>0</c> when the field is not opt-wrapped.
        /// </summary>
        internal int OptKey { get; }

        /// <summary>
        /// The opt wrapper's <c>inv:1</c>: the <see cref="OptKey"/> bool is DOWN while the value is present
        /// (webfig's <c>types.opt.put</c> writes <c>!attrs.inv?1:0</c>). The bridge's 'Admin. MAC Address' is
        /// <c>{opt,id:'b65',inv:1,c:[{macaddr,id:'r66'}]}</c>, and its flag is the API's <c>auto-mac</c>.
        /// </summary>
        internal bool OptInverted { get; set; }

        /// <summary>The <see cref="OptKey"/> bool's value on the wire for an option that is (or is not) present.</summary>
        internal bool OptFlag(bool present) => present != OptInverted;

        /// <summary>
        /// For fields wrapped in a WinBox <c>type:'not'</c> container (an invertible field), the <c>not</c> bool
        /// key carrying the negation flag (1 = negated, e.g. API <c>!established</c>). <c>0</c> when not invertible.
        /// </summary>
        internal int NotKey { get; }

        /// <summary>
        /// For a <c>type:'multitristatearray'</c> field — a list whose elements may each be negated, today only
        /// <c>/system/logging</c>'s <c>topics</c> — the SECOND array key (the <c>.jg</c> <c>oid</c>) carrying the
        /// negated members, while <see cref="Key"/> carries the plain ones. <c>0</c> for every other field.
        /// </summary>
        /// <remarks>
        /// webfig <c>types.multitristatearray.put</c> splits one list into two arrays by the element's negation
        /// flag and writes both; <c>.get</c> reads both back and tags each element. So <c>topics=info,!debug</c>
        /// is <c>{id:[info], oid:[debug]}</c> on the wire — the API's leading '!' is a different KEY, not a
        /// value prefix, which is what distinguishes this from the <see cref="NotKey"/> flag on a scalar.
        /// </remarks>
        internal int OffKey { get; }

        /// <summary>
        /// The <c>.jg</c> <c>scale</c> of an <c>interval</c> field — how many wire units make one second
        /// (<c>types.interval.tostr</c> divides by <c>attrs.scale||1</c>). <c>/system/watchdog</c>'s
        /// 'Ping Start After Boot' declares <c>scale:100</c>, so its 30000 is 300 s, which the API prints as
        /// <c>5m</c>. <c>1</c> when the field declares none.
        /// </summary>
        internal int Scale { get; }

        /// <summary>
        /// The <c>.jg</c> <c>relative:1</c> flag on a <c>dateandtime</c> field: the wire value is an absolute
        /// moment measured on the router's UPTIME clock (in <see cref="Scale"/> units), not unix-epoch
        /// seconds. <c>false</c> for every other field.
        /// </summary>
        /// <remarks>
        /// A third time shape, distinct from both siblings the codec already knows: a plain
        /// <c>dateandtime</c> is an epoch timestamp, an <c>age</c> is a moment on the uptime clock rendered
        /// as its DISTANCE from now, and this is a moment on the uptime clock rendered as an absolute
        /// wall-clock time — which is what RouterOS's API prints for it.
        /// webfig <c>types.dateandtime.tostr</c>:
        /// <c>getNow()-getUptime()+sysres.GMToffset+Math.floor(val/100)</c>, i.e. boot time in the router's
        /// own timezone plus the value's distance from boot (the origin is taken from the router rather than
        /// from the local clock - see <c>WinboxRecordCodec.RouterBootEpochHundredths</c>). The 7.24 catalog
        /// declares it on three fields: <c>/interface</c>'s 'Last Link Up Time' and 'Last Link Down Time',
        /// and wave2's 'First Beacon'.
        /// </remarks>
        internal bool Relative { get; }

        /// <summary>
        /// The <c>.jg</c> <c>postfix</c> — the UNIT a numeric field is expressed in (<c>'s'</c>,
        /// <c>'min'</c>, …). <c>null</c> when the field declares none.
        /// </summary>
        /// <remarks>
        /// webfig does NOT put it in <c>tostr</c>: the view appends it beside the input box, so a
        /// <c>postfix</c> field's <c>tostr</c> is the bare number. RouterOS's API has no such split — it
        /// prints a duration as a duration — so <c>/ip/ipsec/profile</c>'s <c>dpd-interval</c> (an
        /// <c>enm</c>, <c>def:8</c>, <c>postfix:'s'</c>, whose only enum member is <c>disable-dpd</c> at 0)
        /// reads <c>8s</c> over the API and read a bare <c>8</c> here. Only <c>'s'</c> is acted on, and only
        /// when the value falls through the enum map — the postfix says what the NUMBER means, which is
        /// nothing to a value the map has already named.
        /// </remarks>
        internal string? Postfix { get; }

        /// <summary>The postfix says the number counts seconds (<c>'s'</c>).</summary>
        internal bool IsSecondsPostfix => string.Equals(Postfix, "s", StringComparison.Ordinal);

        /// <summary>The postfix says the number counts milliseconds (<c>'ms'</c>).</summary>
        internal bool IsMillisecondsPostfix => string.Equals(Postfix, "ms", StringComparison.Ordinal);

        /// <summary>
        /// The postfix means TIME rather than a unit painted beside the box — the one rule the encoder and the decoder
        /// share, so a field cannot read in one spelling and write in another. 'min', 'MHz', '%' and the rest are units
        /// the API spells the same way WinBox does (a bare number).
        /// </summary>
        internal bool IsTimePostfix => IsSecondsPostfix || IsMillisecondsPostfix;

        /// <summary>
        /// The postfix that is not a unit at all but a BASE: <c>'hex'</c> is webfig saying it paints the base beside
        /// the box, and RouterOS spells it into the value as <c>0x</c>.
        /// </summary>
        internal bool IsHexPostfix => string.Equals(Postfix, "hex", StringComparison.Ordinal);

        /// <summary>
        /// Wire units per second for a field whose postfix says it is a duration: the displayed number is
        /// <c>value/</c><see cref="Scale"/> in that unit, so a millisecond field packs a thousand more of them into a
        /// second than a seconds field does.
        /// </summary>
        internal int TicksPerSecond => IsMillisecondsPostfix ? Scale * 1000 : Scale;

        /// <summary>The unit a zero duration of this field is printed in: <c>0ms</c> or <c>0s</c>.</summary>
        internal string DurationZeroUnit => IsMillisecondsPostfix ? "ms" : "s";

        /// <summary>
        /// For a LIST field, the <c>type</c> of its unnamed element child (<c>c:[{type:'ipaddr'},…]</c>) —
        /// <c>null</c> when the field has no child. webfig renders a list by handing each element to this
        /// type's own <c>tostr</c> (<c>types.multi.tostr</c>), so it is what decides whether a u32 element is
        /// a number, an IP or an enum member.
        /// </summary>
        internal string? ElementUiType { get; }

        /// <summary>
        /// For a LIST whose element is a <c>type:'union'</c> or a <c>type:'tuple'</c>, the element's parts in
        /// <c>.jg</c> order. <c>null</c> for every other field — including a list of plain scalars, which
        /// <see cref="ElementUiType"/> already describes.
        /// </summary>
        /// <remarks>
        /// <para><see cref="ElementUiType"/> answers "union" or "tuple", which says nothing about how an
        /// element reads. Both shapes are live on 7.23.2 and both were reaching the caller as raw numbers:
        /// <c>/snmp/community</c>'s <c>Addresses</c> is a <c>multi</c> of <c>union{network u8/u9,
        /// network6 a16/u17}</c> (the generic nested-message fallback returned <c>::</c> where the API prints
        /// <c>::/0</c>), and <c>/certificate</c>'s <c>Subject Alt. Name</c> is a <c>multi</c> of
        /// <c>tuple{enm u7f, union{ip6addr a7e, ipaddr u7d, string}}</c> joined by <c>':'</c> — which read as
        /// the bare u32 <c>3959728320</c> where the API prints <c>IP:192.168.4.236</c>.</para>
        /// <para>The two are one shape because <c>types.tuple.tostr</c> renders each child through its own
        /// type and joins them with <see cref="ElementSeparator"/>, dropping the parts that render empty —
        /// so a union is simply a tuple of one part with alternatives.</para>
        /// </remarks>
        internal IReadOnlyList<WinboxJgElementPart>? ElementParts { get; }

        /// <summary>
        /// The <c>.jg</c> <c>sep</c> of a <c>tuple</c> element — what joins its parts (<c>':'</c> on a
        /// certificate's subject-alt-name). webfig's default is <c>'/'</c>; <c>null</c> when the element is
        /// not a tuple.
        /// </summary>
        internal string? ElementSeparator { get; }

        /// <summary>
        /// For a message-array list whose element is wrapped in a <c>type:'not'</c>, the M2 key of the
        /// per-element negation flag inside the element's submessage; 0 when it is not wrapped.
        /// </summary>
        /// <remarks>
        /// <c>types.not.tostr</c> renders the element as <c>(flag ? '!' : '') + inner.tostr(…)</c>, so the
        /// flag is a PREFIX on one element rather than on the whole field (contrast <see cref="NotKey"/>,
        /// which negates a scalar, and <see cref="OffKey"/>, where the negated members ride in a second
        /// array). <c>/tool/sniffer</c>'s filters are the live shape:
        /// <c>filter-ip-address="!192.168.251.0/24,10.0.0.1/32"</c> is one message array whose two elements
        /// carry <c>b1=true</c> and <c>b1=false</c>.
        /// </remarks>
        internal int ElementNotKey { get; }

        /// <summary>
        /// The <c>range:1</c> of a LIST's element — whether the second half of each pair is the range END
        /// rather than a netmask. The field-level analogue is <see cref="IsRange"/>; a list declares it on
        /// the element (<c>{type:'network',range:1}</c>), because that is whose <c>tostr</c> reads it.
        /// </summary>
        internal bool ElementIsRange { get; }

        /// <summary>
        /// The API name taken from this declaration's own <c>.jg</c> <c>title</c>, when it has one that
        /// differs from its <c>name</c>; <c>null</c> otherwise.
        /// </summary>
        /// <remarks>
        /// On a FIELD the two are not two spellings of one label: the <c>name</c> is what WinBox paints
        /// beside the box and the <c>title</c> is what RouterOS calls the field —
        /// <c>{name:'Type',title:'Target'}</c> on <c>/system/logging/action</c> is <c>target</c> to the API,
        /// and <c>type</c> is not a field of that table at all. Kept so the harvest can settle the commonest
        /// shape of it: two declarations on ONE key, one conditional and prefixed 'Old'
        /// (<c>{name:'Old Cache Path',title:'Cache Path',on:'oldfileman'}</c> beside
        /// <c>{name:'Cache Path',on:'newfileman'}</c>), where the title says which of the two is the API's.
        /// </remarks>
        internal string? TitleApiName { get; }

        /// <summary>
        /// The <c>.jg</c> <c>def</c> value, when the field declares one. Only interesting for the u32
        /// <b>unset marker</b> <c>0xFFFFFFFF</c>: a field declaring <c>def:4294967295</c> (e.g. a logging
        /// action's <c>Syslog Severity</c>, whose real domain is 0–7) carries that value when it is NOT SET,
        /// and RouterOS's own API omits the field from the record rather than printing a number. An ordinary
        /// default — an IPsec proposal's <c>def:1800</c> lifetime — is a real value the API does print, which
        /// is why only the sentinel is acted on. <c>null</c> when the field declares no <c>def</c>.
        /// </summary>
        internal long? Def { get; }

        /// <summary>The u32 "not set" marker RouterOS uses in a <c>def</c> (see <see cref="Def"/>).</summary>
        internal const long UnsetSentinel = 0xFFFFFFFFL;

        /// <summary>
        /// This field's key with its wire type in bits 27+, the form the unset list
        /// (<see cref="WinboxM2Protocol.SysKey.UnsetFields"/>) names a field by.
        /// </summary>
        /// <remarks>
        /// webfig computes it as <c>id2int[prefix] + parseInt(rest,16)</c> — the same <c>.jg</c> id this
        /// field was parsed from, with the letter turned back into an ftype number. The letter is therefore
        /// part of the identity: a <c>u12</c> and a <c>U12</c> are two fields on one key and name themselves
        /// differently here, exactly as they do in the record.
        /// </remarks>
        internal int TypedFieldId => (WireType.FType() << 27) | Key;

        /// <summary>
        /// The <c>.jg</c> <c>opt:1</c> ATTRIBUTE — "this field may legitimately have no value" — which is a
        /// different thing from the <c>type:'opt'</c> WRAPPER that carries a present-flag bool in
        /// <see cref="OptKey"/>. An attribute-optional field has no flag key: the router says "not set" by
        /// sending a value the field's own domain does not contain.
        /// </summary>
        /// <remarks>
        /// webfig's <c>types.enm.tostr</c> ends exactly on this distinction: a value with no member in the
        /// map renders as the empty string when <c>attrs.opt</c> is set, and as the literal word
        /// <c>unknown</c> when it is not. So <c>opt</c> is what separates "not set" from "we do not know
        /// this value" — and RouterOS's own API takes the first branch by omitting the field.
        /// </remarks>
        internal bool IsOptional { get; }

        /// <summary>
        /// True when <paramref name="value"/> is a number this static enum has no member for AND the field is
        /// <see cref="IsOptional"/> — i.e. the router is saying the field is NOT SET, exactly as webfig reads
        /// it. Live on 7.23.2: an unsigned <c>/certificate</c> row carries <c>Digest Algorithm</c> (map
        /// <c>{4:md5,64:sha1,672:sha256,…}</c>, <c>opt:1</c>) as <c>0</c>, and the API omits
        /// <c>digest-algorithm</c> from that row altogether.
        /// </summary>
        /// <remarks>
        /// Deliberately NOT applied to a non-optional enum: there, an unmapped value is a <c>.jg</c>/router
        /// disagreement worth surfacing rather than swallowing, and webfig itself says <c>unknown</c>
        /// instead of nothing.
        /// <para>Nor to a field whose members come from a dynamic REFERENCE
        /// (<see cref="RefHandler"/>). There the static map is not the domain — it is a <c>defenum</c>
        /// sentinel sitting in front of the referenced list — so a value it has no member for is a
        /// reference id, not "not set". <c>/caps-man/manager</c>'s <c>Certificate</c> is
        /// <c>{def:4294967295,opt:1,values:{defenum defid:0 defname:'auto',values:{dynamic [19,1]}}}</c>:
        /// with a certificate assigned the router sends its id and the API prints the certificate's NAME,
        /// while this rule read the id as unset and dropped the field.</para>
        /// <para>Nor to a <c>number</c> or an <c>interval</c>: a member there is the word for one value
        /// (a PPPoE client's Max MTU, 0 = <c>auto</c>), and every other number is a value too.</para>
        /// </remarks>
        internal bool IsUnmappedOptionalEnum(long value)
            => IsOptional && EnumMap != null && RefHandler == null && UiType != "number" && UiType != "interval"
               && !EnumMap.ContainsKey(unchecked((int)value));

        /// <summary>
        /// For a field declared inside a <c>type:'deck'</c> PANE — the part of a window that WinBox shows only
        /// for one KIND of record (a logging action's memory/disk/remote settings, a queue type's
        /// pcq/red/sfq parameters) — the kind's label, normalized (<c>memory</c>, <c>fq-codel</c>).
        /// <c>null</c> for an ordinary field.
        /// </summary>
        /// <remarks>
        /// RouterOS has no panes: it puts every kind's parameters in one flat record and tells them apart by
        /// prefixing the kind (<c>memory-lines</c>, <c>pcq-rate</c>). Two panes therefore routinely use the
        /// SAME label for different fields — 'Stop on Full' is <c>b4</c> for memory and <c>b6</c> for disk,
        /// and codel/fq-codel repeat all five of theirs — and a per-label field map kept only the first,
        /// leaving the rest unaddressable.
        /// </remarks>
        internal string? PaneKind { get; }

        /// <summary>
        /// The M2 key of the field that SELECTS the pane (the deck's <c>selon</c>, e.g. a logging action's
        /// 'Type' or a queue type's 'Kind'), and the selector values this pane is shown for. A record whose
        /// selector value is not among them is of another kind, and RouterOS omits this field from it
        /// entirely. <c>0</c>/<c>null</c> for an ordinary field.
        /// </summary>
        internal int PaneSelectorKey { get; }

        /// <inheritdoc cref="PaneSelectorKey"/>
        internal int[]? PaneValues { get; }

        /// <summary>
        /// True when this field belongs to a pane that a record with selector value
        /// <paramref name="selectorValue"/> does NOT show — i.e. the field is another kind's, and the record
        /// is not describing it.
        /// </summary>
        internal bool IsForeignPane(long selectorValue)
        {
            if (PaneValues == null || PaneValues.Length == 0) return false;
            foreach (int v in PaneValues) if (v == selectorValue) return false;
            return true;
        }

        /// <summary>
        /// True when this field declares the <see cref="UnsetSentinel"/> as its default and the catalog gives
        /// that number no label of its own — so a record carrying it is telling us the field is not set.
        /// </summary>
        /// <remarks>
        /// A <c>netmask</c> is exempt, because for one all-ones is not a sentinel but a VALUE:
        /// <c>types.netmask.tostr</c> is <c>netmask2len(val)</c>, so 4294967295 is <c>/32</c>. All five
        /// netmask fields in the 7.24 catalog declare it as their default, and RouterOS prints it — the
        /// three stock pcq queue types answer <c>pcq-src-address-mask=32</c> where this rule dropped the
        /// field entirely.
        /// </remarks>
        internal bool IsUnsetValue(long value)
            => value == UnsetSentinel && Def == UnsetSentinel
               && !string.Equals(UiType, "netmask", StringComparison.OrdinalIgnoreCase)
               && (EnumMap == null || !EnumMap.ContainsKey(unchecked((int)UnsetSentinel)));

        internal WinboxJgField(string apiName, int key, M2Type wireType, bool readOnly,
            IReadOnlyDictionary<int, string>? enumMap = null, string? uiType = null, int maskKey = 0,
            WinboxHandler? refHandler = null, int optKey = 0, int notKey = 0, bool isRange = false,
            string? allow = null, long? def = null,
            string? paneKind = null, int paneSelectorKey = 0, int[]? paneValues = null, int offKey = 0,
            bool isOptional = false, string? elementUiType = null, int scale = 1,
            IReadOnlyList<WinboxJgElementPart>? elementParts = null, string? postfix = null,
            string? elementSeparator = null, Tuple<WinboxJgField, WinboxJgField>? pairHalves = null,
            int elementNotKey = 0, bool elementIsRange = false, string? titleApiName = null,
            IReadOnlyList<WinboxJgField>? extraRegistrations = null, bool nonPublic = false,
            long min = 0, int radix = 0, string? prefix = null, int elementScale = 1,
            bool relative = false, IReadOnlyList<WinboxHandler>? refHandlers = null)
        {
            RefHandlers = refHandlers != null && refHandlers.Count > 0 ? refHandlers
                        : refHandler != null ? new[] { refHandler.Value } : null;
            Relative = relative;
            ElementScale = elementScale < 1 ? 1 : elementScale;
            Radix = radix;
            Prefix = prefix;
            Min = min;
            NonPublic = nonPublic;
            TitleApiName = titleApiName;
            ExtraRegistrations = extraRegistrations;
            PairHalves = pairHalves;
            ElementNotKey = elementNotKey;
            ElementIsRange = elementIsRange;
            ElementSeparator = elementSeparator;
            Postfix = postfix;
            ElementParts = elementParts;
            Scale = scale < 1 ? 1 : scale;
            ElementUiType = elementUiType;
            IsOptional = isOptional;
            OffKey = offKey;
            PaneKind = paneKind;
            PaneSelectorKey = paneSelectorKey;
            PaneValues = paneValues;
            Def = def;
            Allow = allow;
            ApiName = apiName;
            Key = key;
            WireType = wireType;
            ReadOnly = readOnly;
            EnumMap = enumMap;
            UiType = uiType;
            MaskKey = maskKey;
            RefHandler = refHandler;
            OptKey = optKey;
            NotKey = notKey;
            IsRange = isRange;
        }

        /// <summary>
        /// The declaration's <c>radix</c> — <c>16</c> when the number is written in hexadecimal, <c>0</c>
        /// when it declares none (webfig's <c>types.number.tostr</c> is
        /// <c>val.toString(attrs.radix||10)</c>).
        /// </summary>
        /// <remarks>
        /// webfig renders the digits BARE and paints the base beside the box; RouterOS prints the <c>0x</c>
        /// as part of the value. Which of the two applies is said by the declaration too: a scalar carries
        /// <c>postfix:'hex'</c>, and inside a compound the <c>0x</c> belongs to the tuple's own
        /// <see cref="Prefix"/> — so <c>port-id</c> is <c>0x80.1</c> and not <c>0x80.0x1</c>, its second
        /// part being decimal.
        /// </remarks>
        internal int Radix { get; }

        /// <summary>
        /// The <c>scale</c> of a list's ELEMENT, which is not the field's own: <c>/caps-man/channel</c>'s
        /// frequency is <c>{multinumber,id:'U6008',c:[{fixedpoint,scale:1000}]}</c>, so the wire carries
        /// 2412000 where the API prints 2412. <c>1</c> when the element declares none.
        /// </summary>
        internal int ElementScale { get; }

        /// <summary>
        /// A compound's <c>prefix</c> — text RouterOS prints in front of the whole joined value. All eight
        /// occurrences in the 7.24 catalog are the STP identifiers' <c>0x</c>.
        /// </summary>
        internal string? Prefix { get; }

        /// <summary>
        /// The declaration's <c>min</c> — the smallest value the window will accept, <c>0</c> when it
        /// declares none.
        /// </summary>
        /// <remarks>
        /// Carried for one reason: it says whether ZERO is inside the field's domain. A window declaring
        /// <c>min:64</c> cannot mean sixty-four-minus-sixty-four by a zero on the wire, and RouterOS prints
        /// a word there instead (<c>mtu=auto</c>). See <c>WinboxRecordCodec.ZeroSpelledAsWord</c>.
        /// </remarks>
        internal long Min { get; }

        /// <summary>
        /// The declaration carried <c>nonpublic:1</c> — WinBox reads the field but never paints it in the
        /// window.
        /// </summary>
        /// <remarks>
        /// A nonpublic field is not decoded into a row: the API does not print it either (the identity window's
        /// <c>Version</c>, <c>/system/resource</c>'s <c>jiffies</c>, <c>/file</c>'s <c>container</c>). It still takes part in the catalog, where it matters when two declarations of one window
        /// claim the same API name. The visible one is
        /// the field the API is talking about, because the pairing is built on what WinBox SHOWS; a
        /// <c>nonpublic</c> declaration is an internal slot that happens to be spelled the same. <c>/file</c>
        /// is the case that forced it: <c>[72]</c> declares both <c>{name:'type',id:'u3',nonpublic:1}</c> —
        /// the numeric file kind — and <c>{name:'Type',id:'s7',ro:1}</c>, the text the API prints. The router
        /// sends both, and with the two competing on equal terms the numeric one claimed the name first and
        /// <c>/file</c> reported <c>type=5</c> where the API says <c>type=directory</c>.
        ///
        /// So a visible declaration DISPLACES a nonpublic one holding the same name in the catalog, whichever
        /// order the two are declared in. Where nothing visible claims the name the nonpublic field keeps it in
        /// the catalog — a condition (<c>on:'freq'</c>) or a shipped synthetic field may still need its key.
        /// </remarks>
        internal bool NonPublic { get; }

        /// <summary>
        /// Further <c>key → field</c> registrations this ONE declaration makes, for a field whose value does
        /// not live at a single key. <c>null</c> for the ordinary case.
        /// </summary>
        /// <remarks>
        /// Two shapes need it, and both are declarations where the LABEL is on the parent and the ids are on
        /// the children (see the M2 protocol findings, §32.7).
        /// <para>A <c>union</c> with <c>single:1</c> is one field with alternative wire encodings, one per
        /// address family, of which the router sends whichever it has: <c>/snmp</c>'s 'Src. Address' is
        /// <c>{ipaddr u1b, ip6addr a1c}</c> and the row carries <c>0x1C</c>. Only the FIRST family was
        /// registered, so a row that used any other one had no field at that key and the API name went
        /// unreported. Each alternative is registered here with its OWN type and <c>maskid</c> — a
        /// <c>network6</c> renders through its prefix length, a <c>network</c> through its mask.</para>
        /// <para>A <c>tuple</c> is one field the API prints as its children joined by the declaration's
        /// <c>sep</c>: <c>/ip/service</c>'s 'Remote' is <c>{ip6addr ad, number ue}</c> printed
        /// <c>192.168.4.31:65504</c>. Every part key registers the SAME compound field, so the row decodes
        /// to the whole value whichever part the reader reaches first, and the parts do not also surface as
        /// fields of their own.</para>
        /// </remarks>
        internal IReadOnlyList<WinboxJgField>? ExtraRegistrations { get; }

        /// <summary>
        /// Every table a dropdown draws its values from, in declaration order — <see cref="RefHandler"/> is the
        /// first. <c>null</c> when the field is not a reference.
        /// </summary>
        /// <remarks>
        /// A <c>values:{type:'pair',c:[…]}</c> merges several sources, and webfig's <c>enm.pair.toString</c>
        /// asks each in turn until one names the value. <c>/queue/tree</c>'s parent is
        /// <c>pair{pair{static global, dynamic [20,0]}, dynamic [20,12]}</c> — an interface or another queue —
        /// and with only the first table searched, a queue parent read back as its raw id <c>*10002C1</c>.
        /// </remarks>
        internal IReadOnlyList<WinboxHandler>? RefHandlers { get; }

        /// <summary>
        /// For a text field that names a record's KIND: the key whose number names the same kind, or <c>0</c>.
        /// </summary>
        /// <remarks>
        /// <c>/interface</c>'s <c>type</c> is the name at <c>0x1001E</c> and the type id at <c>0x10001</c>, and on
        /// an enslaved interface the name key carries its master's id instead. The codec learns id → name from
        /// the rows that carry both and names the slave by its id (see <c>WinboxRecordCodec.LearnKindWords</c>).
        /// </remarks>
        internal int KindIdKey { get; set; }

        /// <summary>
        /// The read-only STATUS half of a list element: a <c>multi</c>'s element tuple whose second member is an
        /// unnamed <c>ro:1</c> tuple. The 6.x route window's Gateway is <c>{tuple,separate:1,c:[{union …},
        /// {tuple,ro:1,c:[on s4, enm u5 (unreachable/reachable/recursive), via U6, U8 interfaces]}]}</c>, and the
        /// 6.x API prints it as a field of its own, <c>gateway-status=192.168.4.1 reachable via  ether1</c>. The
        /// parts are kept apart from <see cref="ElementParts"/>, which describes what a WRITE sends.
        /// </summary>
        internal IReadOnlyList<WinboxJgElementPart>? ElementStatusParts { get; set; }

        /// <summary>
        /// The <c>on:</c> condition that decides whether RouterOS reports this field on a given row, or
        /// <c>null</c> for a field that is always reported. See <see cref="WinboxJgCondition"/>.
        /// </summary>
        /// <remarks>Set once, after the window is parsed: a condition names fields declared anywhere in it.</remarks>
        internal WinboxJgCondition? Condition { get; set; }

        /// <summary>
        /// The window tab the field is declared on, as a normalized label (<c>manual-time-zone</c>), or <c>null</c>
        /// outside any tab. See <c>FieldAliasSet.NotReportedTabs</c>.
        /// </summary>
        internal string? Tab { get; set; }

        /// <summary>
        /// The <c>val</c> of a <c>type:'flag'</c> declaration: the flag is set when the key holds exactly this value
        /// (<c>types.flag.get</c>: <c>val == attrs.val ? 1 : 0</c>), not when it is non-zero. <c>null</c> for any other
        /// field. <c>/routing/bgp/session</c>'s Established is <c>u2c2108</c> with <c>val:6</c>, and a live session
        /// carries 6 there.
        /// </summary>
        internal long? FlagValue { get; set; }

        /// <summary>
        /// A <c>type:'flag'</c> declared <c>inv:1</c>: the flag is set when the key is NOT (<c>types.flag.get</c>:
        /// <c>attrs.inv ? (val ? 0 : 1) : val</c>). <c>/routing/nexthop</c>'s Unresolved is <c>bc3</c> with <c>inv:1</c>; a
        /// resolved nexthop carries true there and the API prints unresolved=false (7.25.3).
        /// </summary>
        internal bool FlagInverted { get; set; }

        /// <summary>
        /// The same field under a different API name — for a field a window gives a label another field of
        /// that window already claimed, and which is therefore reachable only under a qualified name.
        /// </summary>
        /// <summary>
        /// The same field without its pane SELECTOR, for a path whose API prints every pane's fields whatever
        /// the row's kind. The pane KIND stays, so a kind-prefixed name does not change.
        /// </summary>
        internal WinboxJgField WithoutPaneSelector()
            => PaneSelectorKey == 0 ? this
             : new WinboxJgField(ApiName, Key, WireType, ReadOnly, EnumMap, UiType, MaskKey, RefHandler,
                OptKey, NotKey, IsRange, Allow, Def, PaneKind, 0, null, OffKey,
                IsOptional, ElementUiType, Scale, ElementParts, Postfix, ElementSeparator, PairHalves,
                ElementNotKey, ElementIsRange, TitleApiName, ExtraRegistrations, NonPublic, Min, Radix,
                Prefix, ElementScale, Relative, RefHandlers) { Condition = Condition, KindIdKey = KindIdKey, ElementStatusParts = ElementStatusParts, Tab = Tab, OptInverted = OptInverted, FlagValue = FlagValue, FlagInverted = FlagInverted };

        /// <summary>The same field with one more member in its enum map — a word the API prints for a value no table
        /// row and no catalog member names (<c>FieldAliasSet.UnsetWords</c>).</summary>
        internal WinboxJgField WithEnumMember(int value, string word)
        {
            var members = new Dictionary<int, string>();
            if (EnumMap != null) foreach (var kv in EnumMap) members[kv.Key] = kv.Value;
            members[value] = word;
            return new WinboxJgField(ApiName, Key, WireType, ReadOnly, members, UiType, MaskKey, RefHandler,
                OptKey, NotKey, IsRange, Allow, Def, PaneKind, PaneSelectorKey, PaneValues, OffKey,
                IsOptional, ElementUiType, Scale, ElementParts, Postfix, ElementSeparator, PairHalves,
                ElementNotKey, ElementIsRange, TitleApiName, ExtraRegistrations, NonPublic, Min, Radix,
                Prefix, ElementScale, Relative, RefHandlers) { Condition = Condition, KindIdKey = KindIdKey, ElementStatusParts = ElementStatusParts, Tab = Tab, OptInverted = OptInverted, FlagValue = FlagValue, FlagInverted = FlagInverted };
        }

        internal WinboxJgField WithApiName(string apiName)
            => new WinboxJgField(apiName, Key, WireType, ReadOnly, EnumMap, UiType, MaskKey, RefHandler,
                OptKey, NotKey, IsRange, Allow, Def, PaneKind, PaneSelectorKey, PaneValues, OffKey,
                IsOptional, ElementUiType, Scale, ElementParts, Postfix, ElementSeparator, PairHalves,
                ElementNotKey, ElementIsRange, TitleApiName, ExtraRegistrations, NonPublic, Min, Radix,
                Prefix, ElementScale, Relative, RefHandlers) { Condition = Condition, KindIdKey = KindIdKey, ElementStatusParts = ElementStatusParts, Tab = Tab, OptInverted = OptInverted, FlagValue = FlagValue, FlagInverted = FlagInverted };
    }
}
