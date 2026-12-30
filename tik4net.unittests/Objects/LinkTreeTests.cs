// LinkTreeTests.cs — the TikLink menu tree is hand-written; this holds it to the entities' [TikEntity] attributes
// (ARCHITECTURE rule 13): every RouterOS 7 entity is reachable at its router path with the node type its attributes give, no
// child hides a member of its parent, and Docs/link-tree.md records the whole tree so a changed return type is a diff.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Tool;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class LinkTreeTests
    {
        private const string TreeRelativePath = "Docs/link-tree.md";

        /// <summary>
        /// An entity the tree places somewhere other than its <c>[TikEntity]</c> path, with the reason. This is the only
        /// place an alias is allowed.
        /// </summary>
        private static readonly Dictionary<Type, string> Aliases = new Dictionary<Type, string>
        {
            // RouterOS 7 has /tool/ping and /ping, but RouterOS 6 only /ping, so the entity keeps sending /ping.
            [typeof(ToolPing)] = "/tool/ping",
            // /interface/6to4: a C# name cannot start with a digit, so the node is named after the class
            // (maintainer, 2026-12-19). The node still sends /interface/6to4 — it is the entity's path.
            [typeof(tik4net.Objects.Interface.Tunnel.Interface6to4)] = "/interface/interface6to4",
        };

        /// <summary>RouterOS 7 entities not in the tree yet. Must be empty at the 5.1 tag.</summary>
        private static readonly Type[] NotYet = Array.Empty<Type>();

        /// <summary>
        /// Commands with no entity — a <see cref="TikLinkCommand"/> (no parameters, no result) or a
        /// <c>TikLink{Chain}Command</c> type of its own: no attribute finds them, so each is named here by its router path.
        /// </summary>
        private static readonly string[] EntitylessCommands = { "/execute", "/system/backup/save", "/system/reboot", "/system/shutdown", "/tool/wol" };

        // ── The rules ──────────────────────────────────────────────────────────

        [TestMethod]
        public void EveryRouterOs7EntityIsInTheTreeAtItsRouterPath()
        {
            var tree = Walk();
            var placed = tree.Where(n => n.Entity != null).GroupBy(n => n.Entity!).ToDictionary(g => g.Key, g => g.ToList());

            var problems = new List<string>();
            foreach (var entity in Entities())
            {
                var attr = entity.GetCustomAttribute<TikEntityAttribute>()!;
                bool v6Only = attr.MaxRouterOs == "6";
                placed.TryGetValue(entity, out var nodes);
                int count = nodes?.Count ?? 0;

                if (v6Only || NotYet.Contains(entity))
                {
                    if (count != 0)
                        problems.Add(entity.Name + ": " + (v6Only ? "RouterOS 6 only, reachable through OfList<T>() / OfSingle<T>() and not the tree" : "in the tree and on the NotYet list"));
                    continue;
                }

                if (count != 1)
                {
                    problems.Add(entity.Name + ": in the tree " + count + " times");
                    continue;
                }

                string want = TreePath(entity);
                string wantChain = Chain(want);
                if (nodes![0].Chain != wantChain)
                    problems.Add(entity.Name + ": at Link." + nodes[0].Chain + ", its path " + want + " says Link." + wantChain);
            }

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void EachEntityNodeHasTheTypeItsAttributesGive()
        {
            var problems = Walk().Where(n => n.Entity != null && n.Type != RuleType(n.Entity))
                .Select(n => "Link." + n.Chain + ": " + Display(n.Type) + ", the attributes give " + Display(RuleType(n.Entity!)))
                .ToList();

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void EachPureMenuIsNamedForItsPathAndLeadsToAnEntityOrACommand()
        {
            var tree = Walk();
            var problems = new List<string>();
            foreach (var menu in tree.Where(n => typeof(TikLinkMenu).IsAssignableFrom(n.Type)))
            {
                string want = "TikLink" + menu.Chain.Replace(".", "") + "Menu";
                if (menu.Type.Name != want)
                    problems.Add("Link." + menu.Chain + ": " + menu.Type.Name + ", expected " + want);
                // An empty menu is a dead end; /system/backup leads to a command with no entity (backup save).
                if (!tree.Any(n => (n.Entity != null || IsEntitylessCommand(n.Type)) && n.Chain.StartsWith(menu.Chain + ".", StringComparison.Ordinal)))
                    problems.Add("Link." + menu.Chain + ": no entity and no command under it");
            }

            var menuTypes = typeof(TikLinkMenu).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(TikLinkMenu)));
            foreach (var type in menuTypes)
            {
                int count = tree.Count(n => n.Type == type);
                if (count != 1)
                    problems.Add(type.Name + ": in the tree " + count + " times");
            }

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void EveryEntitylessCommandIsListed()
        {
            var found = Walk().Where(n => IsEntitylessCommand(n.Type)).Select(n => n.Chain).OrderBy(c => c, StringComparer.Ordinal).ToArray();
            var listed = EntitylessCommands.Select(Chain).OrderBy(c => c, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(listed, found, "Entity-less commands in the tree: " + string.Join(", ", found));
        }

        [TestMethod]
        public void EachEntitylessCommandIsAtItsOwnPath()
        {
            // The check an entity node gets from [TikEntity]: the node sends the command its place in the tree names.
            var problems = Walk().Where(n => IsEntitylessCommand(n.Type))
                .Select(n => new { n.Chain, Path = CommandPathOf(n) })
                .Where(x => Chain(x.Path) != x.Chain)
                .Select(x => "Link." + x.Chain + " sends " + x.Path + ", which is Link." + Chain(x.Path))
                .ToList();

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void EachCommandTypeIsNamedForItsPathAndInTheTreeOnce()
        {
            var tree = Walk();
            var problems = new List<string>();
            foreach (var node in tree.Where(n => IsEntitylessCommand(n.Type) && n.Type != typeof(TikLinkCommand)))
            {
                string want = "TikLink" + node.Chain.Replace(".", "") + "Command";
                if (node.Type.Name != want)
                    problems.Add("Link." + node.Chain + ": " + node.Type.Name + ", expected " + want);
            }

            foreach (var type in typeof(TikLinkCommand).Assembly.GetTypes().Where(t => t.IsPublic && IsEntitylessCommand(t) && t != typeof(TikLinkCommand)))
            {
                int count = tree.Count(n => n.Type == type);
                if (count != 1)
                    problems.Add(type.Name + ": in the tree " + count + " times");
            }

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void EveryCommandHelperClassHasItsNode()
        {
            // SystemRebootCommandExtensions serves /system/reboot: a command helper the tree does not reach is either
            // misnamed or missing its node, and a TikLink caller never finds it.
            var commandChains = Walk().Where(n => IsEntitylessCommand(n.Type))
                .Select(n => n.Chain.Replace(".", ""))
                .ToHashSet(StringComparer.Ordinal);

            var orphans = typeof(TikEntityAttribute).Assembly.GetTypes()
                .Where(t => t.IsClass && t.IsPublic && t.IsAbstract && t.IsSealed)   // static
                .Where(t => t.Name.EndsWith("CommandExtensions", StringComparison.Ordinal) && !t.Name.StartsWith("Tik", StringComparison.Ordinal))
                // /export is a verb of the nodes, not a node: EachConfigurationMenuExportsItsOwnPath.
                .Where(t => t != typeof(ExportCommandExtensions))
                .Where(t => !commandChains.Contains(t.Name.Substring(0, t.Name.Length - "CommandExtensions".Length)))
                .Select(t => t.Name)
                .ToList();

            Assert.AreEqual(0, orphans.Count, "Command helpers with no node in the tree: " + string.Join(", ", orphans));
        }

        [TestMethod]
        public void EachConfigurationMenuExportsItsOwnPath()
        {
            // Measured on 7.21.5 and 7.25.3: a menu, a writable list and a settings menu have `export`; a read-only list,
            // a list with remove alone and a command do not.
            var tree = Walk();
            var problems = new List<string>();
            foreach (var node in tree)
            {
                var definition = node.Type.IsGenericType ? node.Type.GetGenericTypeDefinition() : node.Type;
                bool holdsConfiguration = node.Type.IsSubclassOf(typeof(TikLinkMenu)) || definition == typeof(TikLinkList<>)
                    || definition == typeof(TikLinkOrderedList<>) || definition == typeof(TikLinkSettableList<>) || definition == typeof(TikLinkSingleton<>);
                if (holdsConfiguration != typeof(ITikLinkExportable).IsAssignableFrom(node.Type))
                    problems.Add("Link." + node.Chain + ": " + Display(node.Type) + (holdsConfiguration ? " cannot" : " can") + " export");
                else if (holdsConfiguration)
                {
                    string want = node.Entity?.GetCustomAttribute<TikEntityAttribute>()!.EntityPath ?? RouterPath(node, tree);
                    string? path = ((ITikLinkExportable)Build(node)).ExportPath;
                    if (path != want)
                        problems.Add("Link." + node.Chain + " exports " + path + ", its menu is " + want);
                }
            }

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void NoChildHidesAMemberOfItsParent()
        {
            // A child named like a member of the node it hangs on (InnerConnection, a verb, a menu verb declared as an
            // extension) would hide that member or be hidden by it. Two children of one name on one parent, from two
            // static classes, compile and fail only where they are used.
            var problems = new List<string>();
            foreach (var group in Edges().GroupBy(e => e.Receiver))
            {
                var members = MemberNames(group.Key);
                foreach (var edge in group)
                {
                    if (members.Contains(edge.Name))
                        problems.Add(Display(group.Key) + "." + edge.Name + ": hides a member of the node");
                }

                foreach (var dup in group.GroupBy(e => e.Name).Where(g => g.Count() > 1))
                    problems.Add(Display(group.Key) + "." + dup.Key + ": declared " + dup.Count() + " times");
            }

            Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
        }

        [TestMethod]
        public void TheTrackedTreeMatchesTheCode()
        {
            string generated = BuildMarkdown(Walk());
            string path = ResolveRepoFile(TreeRelativePath);

            if (Environment.GetEnvironmentVariable("TIK4NET_UPDATE_DOCS") == "1")
            {
                File.WriteAllText(path, generated);
                Assert.Inconclusive("TIK4NET_UPDATE_DOCS=1 - rewrote " + TreeRelativePath + ". Re-run without it.");
            }

            string tracked = File.ReadAllText(path).Replace("\r\n", "\n");
            Assert.AreEqual(tracked, generated,
                "The TikLink tree changed. Re-run this test with TIK4NET_UPDATE_DOCS=1 to regenerate " + TreeRelativePath
                + "; a changed node type there is a changed return type, a breaking change once it has shipped.");
        }

        // ── The tree, read from the extension members ──────────────────────────

        private sealed class Node
        {
            public Node(string chain, Type type)
            {
                Chain = chain;
                Type = type;
                Entity = type.IsGenericType ? type.GetGenericArguments()[0] : null;
            }

            /// <summary>The property names after <c>Link</c>, dot-separated.</summary>
            public string Chain { get; }

            public Type Type { get; }

            public Type? Entity { get; }
        }

        private sealed class Edge
        {
            public Edge(Type receiver, string name, Type child)
            {
                Receiver = receiver;
                Name = name;
                Child = child;
            }

            public Type Receiver { get; }

            public string Name { get; }

            public Type Child { get; }
        }

        private static IEnumerable<Type> ExtensionClasses()
            => typeof(TikLink).Assembly.GetTypes()
                .Where(t => t.IsPublic && t.IsAbstract && t.IsSealed && t.Namespace == "tik4net.Link");

        /// <summary>
        /// The extension properties, as the compiler emits them: a static <c>get_X(receiver)</c> in the declaring class.
        /// </summary>
        private static List<Edge> Edges()
            => ExtensionClasses()
                .SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(m => m.Name.StartsWith("get_", StringComparison.Ordinal) && m.GetParameters().Length == 1)
                .Select(m => new Edge(m.GetParameters()[0].ParameterType, m.Name.Substring(4), m.ReturnType))
                .Where(e => e.Receiver != typeof(ITikConnection))
                .ToList();

        private static List<Node> Walk()
        {
            var edges = Edges().ToLookup(e => e.Receiver);
            var nodes = new List<Node>();
            var queue = new Queue<Node>(new[] { new Node("", typeof(TikLink)) });
            while (queue.Count > 0)
            {
                var parent = queue.Dequeue();
                foreach (var edge in edges[parent.Type])
                {
                    var child = new Node(parent.Chain.Length == 0 ? edge.Name : parent.Chain + "." + edge.Name, edge.Child);
                    nodes.Add(child);
                    if (nodes.Count > 10000)
                        Assert.Fail("The tree does not end: a node type is its own descendant at Link." + child.Chain);
                    queue.Enqueue(child);
                }
            }

            return nodes;
        }

        /// <summary>A node for a command with no entity: <see cref="TikLinkCommand"/>, or a <c>TikLink…Command</c> type of its own.</summary>
        private static bool IsEntitylessCommand(Type type)
            => type == typeof(TikLinkCommand)
               || (!type.IsGenericType && type.Namespace == "tik4net.Link"
                   && type.Name.StartsWith("TikLink", StringComparison.Ordinal) && type.Name.EndsWith("Command", StringComparison.Ordinal));

        /// <summary>The node, built down its chain over a fake connection: each is created by its parent's property, as a caller's would be.</summary>
        private static object Build(Node node)
        {
            object current = new TikLink(new tik4net.Testing.TikFakeConnection());
            var edges = Edges();
            foreach (string name in node.Chain.Split('.'))
            {
                var edge = edges.Single(e => e.Receiver == current.GetType() && e.Name == name);
                var getter = ExtensionClasses()
                    .SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    .Single(m => m.Name == "get_" + name && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == edge.Receiver);
                current = getter.Invoke(null, new[] { current })!;
            }

            return current;
        }

        /// <summary>The command a node with no entity sends: its internal <c>CommandPath</c>.</summary>
        private static string CommandPathOf(Node node)
        {
            object current = Build(node);
            var property = current.GetType().GetProperty("CommandPath", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(property, "Link." + node.Chain + ": " + current.GetType().Name + " has no CommandPath");
            return (string)property!.GetValue(current)!;
        }

        private static IEnumerable<Type> Entities()
            => typeof(TikEntityAttribute).Assembly.GetTypes()
                .Where(t => t.IsPublic && t.GetCustomAttribute<TikEntityAttribute>() != null);

        private static string TreePath(Type entity)
            => Aliases.TryGetValue(entity, out var alias) ? alias : entity.GetCustomAttribute<TikEntityAttribute>()!.EntityPath;

        /// <summary><c>/ip/firewall/address-list</c> → <c>Ip.Firewall.AddressList</c>.</summary>
        private static string Chain(string path)
            => string.Join(".", path.Trim('/').Split('/')
                .Select(seg => string.Concat(seg.Split('-', '.').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)))));

        /// <summary>Rule 13: the node type the entity's attributes give.</summary>
        private static Type RuleType(Type entity)
        {
            var attr = entity.GetCustomAttribute<TikEntityAttribute>()!;
            var ops = attr.SupportedOperations;
            bool add = (ops & TikEntityOperations.Add) != 0, set = (ops & TikEntityOperations.Set) != 0, remove = (ops & TikEntityOperations.Remove) != 0;

            Type node;
            if (attr.LoadCommand.Length == 0)
                node = typeof(TikLinkCommand<>);
            else if (attr.IsSingleton)
                node = set ? typeof(TikLinkSingleton<>) : typeof(TikLinkReadOnlySingleton<>);
            else if (!add && !set && !remove)
                node = typeof(TikLinkReadOnlyList<>);
            else if (remove && !add && !set)
                node = typeof(TikLinkDeletableList<>);
            else if (set && !add && !remove)
                node = typeof(TikLinkSettableList<>);
            else if (attr.IsOrdered)
                node = typeof(TikLinkOrderedList<>);
            else
                node = typeof(TikLinkList<>);

            return node.MakeGenericType(entity);
        }

        /// <summary>The names a child of <paramref name="receiver"/> must not take: its own members and the extension methods on it.</summary>
        private static HashSet<string> MemberNames(Type receiver)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in receiver.GetMembers(BindingFlags.Public | BindingFlags.Instance))
                names.Add(member.Name);

            foreach (var method in ExtensionClasses().SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)))
            {
                var parameters = method.GetParameters();
                if (method.Name.StartsWith("get_", StringComparison.Ordinal) || method.Name.StartsWith("set_", StringComparison.Ordinal) || parameters.Length == 0)
                    continue;
                if (Applies(parameters[0].ParameterType, receiver))
                    names.Add(method.Name);
            }

            return names;
        }

        private static bool Applies(Type parameter, Type receiver)
        {
            if (!parameter.ContainsGenericParameters)
                return parameter.IsAssignableFrom(receiver);

            var definition = parameter.IsGenericType ? parameter.GetGenericTypeDefinition() : null;
            for (var t = receiver; t != null; t = t.BaseType)
            {
                if (definition != null && t.IsGenericType && t.GetGenericTypeDefinition() == definition)
                    return true;
            }

            return definition == null; // an unconstrained generic receiver applies to everything
        }

        // ── Docs/link-tree.md ──────────────────────────────────────────────────

        private static string BuildMarkdown(List<Node> tree)
        {
            var sb = new StringBuilder();
            sb.Append("<!-- GENERATED by tik4net.unittests LinkTreeTests - do not edit by hand. -->\n\n");
            sb.Append("# The TikLink menu tree\n\n");
            sb.Append("Every node under `connection.Link`, with the type its property returns. The tree mirrors the menus of the latest\n");
            sb.Append("RouterOS 7; an entity only RouterOS 6 has is reached through `connection.Link.OfList<T>()` or `OfSingle<T>()`.\n");
            sb.Append("A changed node type is a changed return type: regenerate this file with `TIK4NET_UPDATE_DOCS=1` and review the diff.\n\n");
            sb.Append("`connection.Link` and every node here that is a `…Menu`, `TikLinkList`, `TikLinkOrderedList`, `TikLinkSettableList` or\n");
            sb.Append("`TikLinkSingleton` also has `Export` and `ExportToFile`, for its own menu.\n");

            foreach (var top in tree.Where(n => !n.Chain.Contains('.')).OrderBy(n => n.Chain, StringComparer.Ordinal))
            {
                sb.Append("\n## Link.").Append(top.Chain).Append("\n\n");
                sb.Append("| Router path | Property | Node |\n|---|---|---|\n");
                foreach (var node in tree.Where(n => n.Chain == top.Chain || n.Chain.StartsWith(top.Chain + ".", StringComparison.Ordinal))
                    .Select(n => new { Node = n, Path = RouterPath(n, tree) })
                    .OrderBy(x => x.Path, StringComparer.Ordinal))
                {
                    string sent = node.Node.Entity?.GetCustomAttribute<TikEntityAttribute>()!.EntityPath ?? node.Path;
                    sb.Append("| `").Append(node.Path).Append('`')
                        .Append(sent == node.Path ? "" : " (sends `" + sent + "`)")
                        .Append(" | `Link.").Append(node.Node.Chain).Append("` | `").Append(Display(node.Node.Type)).Append("` |\n");
                }
            }

            return sb.ToString();
        }

        /// <summary>A node's router path: its entity's or its command's, or for a pure menu the prefix of either under it.</summary>
        private static string RouterPath(Node node, List<Node> tree)
        {
            if (node.Entity != null)
                return TreePath(node.Entity);
            if (IsEntitylessCommand(node.Type))
                return CommandPathOf(node);

            int depth = node.Chain.Split('.').Length;
            var below = tree.First(n => (n.Entity != null || IsEntitylessCommand(n.Type)) && n.Chain.StartsWith(node.Chain + ".", StringComparison.Ordinal));
            string belowPath = below.Entity != null ? TreePath(below.Entity) : CommandPathOf(below);
            return "/" + string.Join("/", belowPath.Trim('/').Split('/').Take(depth));
        }

        private static string Display(Type type)
            => type.IsGenericType
                ? type.Name.Substring(0, type.Name.IndexOf('`')) + "<" + string.Join(", ", type.GetGenericArguments().Select(Display)) + ">"
                : type.Name;

        private static string ResolveRepoFile(string relativePath)
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tik4net.sln")))
                dir = dir.Parent;

            Assert.IsNotNull(dir, "Could not find the repository root (no tik4net.sln above " + AppDomain.CurrentDomain.BaseDirectory + ").");
            return Path.Combine(dir!.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
