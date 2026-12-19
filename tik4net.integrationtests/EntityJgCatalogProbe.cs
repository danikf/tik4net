// EntityJgCatalogProbe.cs — probe: what the router's own WinBox catalog (.jg) says about every entity property.
// Audit for the 5.0 entity value model, companion of EntityDefaultValueProbe.
//
// WHY THIS EXISTS. The lab routers hold rows of few kinds, so a sweep of printed rows cannot say which fields apply
// to which kind of row, nor whether a DefaultValue attribute is right. WinBox (and WebFig) must know both to draw a
// window: a field sits in a `deck` pane shown only for some values of a selector (mangle passthrough: the
// mark-* actions), and a new row's box is filled from the field's `def`. The catalog is per RouterOS version, so a
// field the version lacks is not in it at all.
//
// Per property it reports:
//   MISSING      — no field of that API name in this router's catalog: this version lacks it, or no WinBox window
//                  shows it (compare the two routers' reports to tell which).
//   KIND         — the field applies only to rows whose <selector> is one of the listed values; the router leaves
//                  it out of other rows (IfPrintedIn territory in a merge).
//   DEFAULT      — the catalog's def rendered as the API prints it, against the attribute's DefaultValue, both run
//                  through the entity's own converter (so no/false spellings compare equal): MISMATCH, UNSET (the
//                  catalog's def is the "not set" marker), or match (counted only).
//   VALUES       — a field that holds several values or takes a '!': the catalog's UI type, a '!' for the whole
//                  field (not:), a '!' per member (members: multitristate[array], or a list whose element is wrapped
//                  in 'not'), the element type, against the property's type and Negatable flag. The inventory for
//                  TikValueList (_notes/5.0/features/value-lists.md, step 1).
//
// It reads the catalog only — no rows. Resolution goes through the WinBox native transport's own resolver, so a
// field the transport cannot map shows as MISSING too; the path-map audit covers that separately.
//
// Environment:
//   TIK4NET_JG_ROUTER  "lab" (default) or "romonTarget" — the second lab router from App.config (RouterOS 6)
//   TIK4NET_JG_OUT     report file (default: TestResults/v5/jg-<router>.txt under the solution)
//
// [Ignore] keeps it out of the matrix — run via --filter EntityJgCatalogProbe with the attribute removed.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using tik4net;
using tik4net.Objects;
using tik4net.Winbox;
using tik4net.WinboxNative;

namespace tik4net.integrationtests
{
    [Ignore("Catalog audit — reads the WinBox .jg catalog of a live router. Remove the attribute to run.")]
    [TestClass]
    [TestCategory(TestCategories.LegIndependent)]
    public class EntityJgCatalogProbe : LockedTestBase
    {
        private static readonly HashSet<string> VerbPaths = new HashSet<string>(StringComparer.Ordinal)
        {
            "/ping", "/tool/romon/ping", "/tool/torch", "/tool/traceroute", "/interface/monitor-traffic",
        };

        [TestMethod]
        public void AuditEntitiesAgainstTheWinboxCatalog()
        {
            string routerKind = Environment.GetEnvironmentVariable("TIK4NET_JG_ROUTER") ?? "lab";
            bool romonTarget = string.Equals(routerKind, "romonTarget", StringComparison.OrdinalIgnoreCase);

            var entities = typeof(TikEntityAttribute).Assembly.GetTypes()
                .Select(t => new { Type = t, Attr = t.GetCustomAttribute<TikEntityAttribute>() })
                .Where(x => x.Attr != null && !x.Type.IsAbstract && x.Attr.LoadCommand != "")
                .Where(x => !VerbPaths.Contains(x.Attr.EntityPath) && !x.Attr.EntityPath.EndsWith("/monitor", StringComparison.Ordinal))
                .OrderBy(x => x.Attr.EntityPath, StringComparer.Ordinal)
                .ThenBy(x => x.Type.Name, StringComparer.Ordinal)
                .ToList();

            string outPath = Environment.GetEnvironmentVariable("TIK4NET_JG_OUT")
                ?? Path.Combine(SolutionDir(), "TestResults", "v5", $"jg-{routerKind}.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));

            var missing = new StringBuilder();
            var kind = new StringBuilder();
            var mismatch = new StringBuilder();
            var unset = new StringBuilder();
            var noHandler = new StringBuilder();
            var labels = new StringBuilder();
            var defaults = new StringBuilder();
            var labelIssues = new StringBuilder();
            var valueShapes = new StringBuilder();
            var durationsAsString = new StringBuilder();
            int nValues = 0, nDurationsAsString = 0;
            int nLabelOk = 0, nLabelIssue = 0;
            int nFields = 0, nMissing = 0, nKind = 0, nMatch = 0, nMismatch = 0, nUnset = 0, nNoDef = 0, nNoAttr = 0;
            string version;

            using (var connection = (WinboxNativeConnection)Open(romonTarget))
            {
                version = connection.LoadSingle<tik4net.Objects.TikSystem.SystemResource>().Version.Value ?? "?";
                foreach (var entity in entities)
                {
                    var metadata = Metadata(entity.Type);
                    string label = $"{metadata.EntityPath} ({entity.Type.Name})";
                    var described = connection.DescribeFields(metadata.EntityPath);
                    if (described == null)
                    {
                        noHandler.AppendLine(label);
                        continue;
                    }
                    var byName = new Dictionary<string, (string ApiName, WinboxJgField Field, Func<object, string> Render)>(StringComparer.Ordinal);
                    foreach (var d in described)
                        if (!byName.ContainsKey(d.ApiName))
                            byName[d.ApiName] = d;
                    var byKey = described.GroupBy(d => d.Field.Key).ToDictionary(g => g.Key, g => g.First());

                    foreach (var p in metadata.Properties.Where(p => p.FieldName != TikSpecialProperties.Id))
                    {
                        nFields++;
                        var names = new[] { p.FieldName }.Concat(p.AlternateNames).ToArray();
                        string hit = names.FirstOrDefault(byName.ContainsKey);
                        string ro = p.IsReadOnly ? " [ro]" : "";
                        if (hit == null)
                        {
                            nMissing++;
                            missing.AppendLine($"{metadata.EntityPath} {p.FieldName}{ro}");
                            if (p.WinboxLabel != null)
                            {
                                nLabelIssue++;
                                labelIssues.AppendLine($"{label} {p.FieldName}: attribute label {Quote(p.WinboxLabel)} — no such field in this version's catalog");
                            }
                            continue;
                        }
                        var (_, field, render) = byName[hit];

                        string valueShape = ValueShape(field);
                        if (valueShape != null)
                        {
                            nValues++;
                            valueShapes.AppendLine($"{metadata.EntityPath}	{p.FieldName}{ro}	{valueShape}	"
                                + $"{TypeName(p.ValueType)}{(p.IsNegatable ? " Negatable" : "")}	{entity.Type.Name}.{p.PropertyName}");
                        }

                        // A duration the property declares as a string: the catalog draws it as an interval, an age, or
                        // a number counted in seconds or milliseconds. The duration ratchet finds durations by name and
                        // cannot see one whose name says nothing about time (store-leases-disk).
                        if (p.ValueType == typeof(string)
                            && (field.UiType == "interval" || field.UiType == "age" || field.IsTimePostfix))
                        {
                            nDurationsAsString++;
                            durationsAsString.AppendLine($"{metadata.EntityPath}	{p.FieldName}{ro}	{field.UiType}{(field.Postfix != null ? " " + field.Postfix : "")}	{entity.Type.Name}.{p.PropertyName}");
                        }

                        string suggested = SuggestLabel(connection, field, byName);
                        if (suggested != null)
                        {
                            labels.AppendLine($"{entity.Type.FullName}|{p.PropertyName}|{p.FieldName}|{suggested}");
                            if (p.WinboxLabel != null)
                            {
                                if (p.WinboxLabel == suggested) nLabelOk++;
                                else
                                {
                                    // What the declared label does on THIS version: nothing (the catalog lacks it, so the
                                    // heuristic decides), or a CONFLICT - it names another field, and the native
                                    // transport would read and write that one instead.
                                    var hint = WinboxFieldResolver.NormalizeLabelHints(new[] { new KeyValuePair<string, string>(p.FieldName, p.WinboxLabel) });
                                    string hinted = hint != null && hint.TryGetValue(p.FieldName, out string n) ? n : null;
                                    bool conflict = hinted != null && byName.TryGetValue(hinted, out var other) && other.Field.Key != field.Key;
                                    nLabelIssue++;
                                    labelIssues.AppendLine($"{(conflict ? "CONFLICT" : "ignored")} {label} {p.FieldName}: attribute label "
                                        + $"{Quote(p.WinboxLabel)}, catalog {Quote(suggested)}");
                                }
                            }
                        }

                        if (field.PaneSelectorKey != 0 && field.PaneValues != null && field.PaneValues.Length > 0)
                        {
                            nKind++;
                            string selectorName = byKey.TryGetValue(field.PaneSelectorKey, out var sel) ? sel.ApiName : "?";
                            var map = sel.Field?.EnumMap;
                            string values = string.Join("|", field.PaneValues.Select(v =>
                                map != null && map.TryGetValue(v, out string l) ? WinboxFieldResolver.NormalizeLabel(l) : v.ToString()));
                            kind.AppendLine($"{label} {p.FieldName}{ro}: only when {selectorName} = {values}");
                        }

                        string declared = entity.Type.GetProperty(p.PropertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetCustomAttribute<TikPropertyAttribute>()?.DefaultValue;
                        if (!field.Def.HasValue) { nNoDef++; continue; }
                        object raw = field.WireType == M2Type.Bool ? (object)(field.Def.Value != 0) : field.Def.Value;
                        if (declared == null)
                        {
                            nNoAttr++;
                            string suggestedDefault;
                            try { suggestedDefault = render(raw); }
                            catch (Exception) { suggestedDefault = null; }
                            if (suggestedDefault != null)
                                defaults.AppendLine($"{entity.Type.Name}|{p.PropertyName}|{p.FieldName}|{suggestedDefault}");
                            continue;
                        }
                        string catalogDefault;
                        try { catalogDefault = render(raw); }
                        catch (Exception ex) { catalogDefault = "<" + ex.GetType().Name + ">"; }
                        if (catalogDefault == null)
                        {
                            nUnset++;
                            unset.AppendLine($"{label} {p.FieldName}{ro}: attribute {Quote(declared)}, catalog def {field.Def} = not set");
                            continue;
                        }
                        if (Canonical(entity.Type, p, declared) == Canonical(entity.Type, p, catalogDefault))
                            nMatch++;
                        else
                        {
                            nMismatch++;
                            mismatch.AppendLine($"{label} {p.FieldName}{ro}: attribute {Quote(declared)}, catalog {Quote(catalogDefault)}");
                        }
                    }
                }
            }

            var report = new StringBuilder();
            report.AppendLine($"# WinBox catalog audit — router={routerKind}, RouterOS {version} — {DateTime.Now:yyyy-MM-dd HH:mm}");
            report.AppendLine($"# properties {nFields}: missing {nMissing}; kind-dependent {nKind}; default match {nMatch}, "
                + $"MISMATCH {nMismatch}, catalog-unset {nUnset}, no catalog def {nNoDef}, no attribute {nNoAttr}");
            report.AppendLine();
            report.AppendLine($"# WinboxLabel attributes: match {nLabelOk}, issues {nLabelIssue}");
            report.AppendLine($"# multi-value or negatable fields: {nValues}");
            report.AppendLine();
            report.AppendLine("## LABEL ISSUES — a declared WinboxLabel this catalog does not confirm");
            report.Append(labelIssues);
            report.AppendLine();
            report.AppendLine("## DEFAULT MISMATCH — the attribute's DefaultValue is not the catalog's def");
            report.Append(mismatch);
            report.AppendLine();
            report.AppendLine("## DEFAULT UNSET — the catalog's def is the not-set marker; the attribute names a value");
            report.Append(unset);
            report.AppendLine();
            report.AppendLine("## KIND — applies only to some rows (the router leaves it out of the others)");
            report.Append(kind);
            report.AppendLine();
            report.AppendLine("## NO HANDLER — the path is in no WinBox window of this version");
            report.Append(noHandler);
            report.AppendLine();
            report.AppendLine("## MISSING — no field of this name in this version's catalog (path field)");
            report.Append(missing);
            report.AppendLine();
            report.AppendLine("## VALUES — several values or a '!' (path, field, ui type + negation + element, property type, property)");
            report.Append(valueShapes);
            report.AppendLine();
            report.AppendLine($"## DURATION AS STRING — a string property the catalog draws as a time ({nDurationsAsString}; path, field, ui type, property)");
            report.Append(durationsAsString);
            report.AppendLine();
            report.AppendLine("## LABELS — suggested WinboxLabel per property (type|property|field|label), for the generator");
            report.Append(labels);
            report.AppendLine();
            report.AppendLine("## DEFAULTS — the catalog's def for a property with no DefaultValue (type|property|field|default), for the generator");
            report.Append(defaults);
            File.WriteAllText(outPath, report.ToString());
            Console.WriteLine(report.ToString().Split('\n')[1] + " → " + outPath);
        }

        // The WinboxLabel that names this field: its .jg label, qualified by pane kind or tab only where the plain label
        // would resolve to another field of the window (see TikPropertyAttribute.WinboxLabel).
        private static string SuggestLabel(WinboxNativeConnection connection, WinboxJgField field,
            Dictionary<string, (string ApiName, WinboxJgField Field, Func<object, string> Render)> byName)
        {
            string raw = connection.CatalogLabelOf(field);
            if (string.IsNullOrEmpty(raw))
                return null;
            string plain = WinboxFieldResolver.NormalizeLabel(raw);
            if (byName.TryGetValue(plain, out var owner) && owner.Field.Key == field.Key)
                return raw;
            if (!string.IsNullOrEmpty(field.PaneKind))
                return field.PaneKind + ": " + raw;
            string apiName = field.ApiName;
            if (apiName.EndsWith("-" + plain, StringComparison.Ordinal))
                return apiName.Substring(0, apiName.Length - plain.Length - 1) + ": " + raw;
            return raw;
        }

        // How a field holds its value, when it holds several or takes a '!': null for a plain scalar.
        private static string ValueShape(WinboxJgField field)
        {
            string ui = field.UiType ?? M2Types.JgName(field.WireType);
            bool multi = ui.StartsWith("multi", StringComparison.Ordinal) || ui.EndsWith("list", StringComparison.Ordinal)
                         || field.ElementUiType != null || field.ElementSeparator != null;
            bool members = WinboxFieldResolver.IsPerMemberNegatedList(field.UiType) || field.ElementNotKey != 0;
            if (!multi && !members && field.NotKey == 0)
                return null;
            var shape = new StringBuilder(ui);
            if (field.NotKey != 0) shape.Append(" not:whole");
            if (members) shape.Append(" not:members");
            if (field.ElementUiType != null) shape.Append(" element:" + field.ElementUiType);
            if (field.ElementSeparator != null) shape.Append(" sep:'" + field.ElementSeparator + "'");
            if (field.ElementIsRange || field.IsRange) shape.Append(" range");
            return shape.ToString();
        }

        private static string TypeName(Type type)
            => type.IsEnum && type.GetCustomAttribute<FlagsAttribute>() != null ? type.Name + " [Flags]" : type.Name;

        // The form the entity writes a value in: through its own converter, so "no" and "false" agree.
        private static string Canonical(Type entityType, TikEntityPropertyAccessor p, string value)
        {
            try
            {
                var fresh = Activator.CreateInstance(entityType, nonPublic: true);
                p.SetEntityValue(fresh, value);
                return p.GetEntityValue(fresh) ?? "";
            }
            catch (Exception) { return value; }
        }

        private static ITikConnection Open(bool romonTarget)
        {
            if (!romonTarget)
                return TestBase.LabSetup(TikConnectionType.WinboxNative).Create(TikConnectionType.WinboxNative);
            return new TikConnectionSetup(
                    TikRouterAddress.FromHost(LabConfig.Get("romonTargetHost")),
                    LabConfig.Get("romonTargetUser"),
                    LabConfig.Get("romonTargetPass") ?? "")
                .Create(TikConnectionType.WinboxNative);
        }

        private static TikEntityMetadata Metadata(Type type)
            => (TikEntityMetadata)typeof(TikEntityMetadataCache).GetMethod(nameof(TikEntityMetadataCache.GetMetadata))
                .MakeGenericMethod(type).Invoke(null, null);

        private static string Quote(string value) => "\"" + value + "\"";

        private static string SolutionDir()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tik4net.sln")))
                dir = dir.Parent;
            return dir?.FullName ?? Directory.GetCurrentDirectory();
        }
    }
}
