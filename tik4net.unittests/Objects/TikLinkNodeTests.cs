// TikLinkNodeTests.cs — the TikLink node types: each verb is one call of the mapper verb of the same
// name, so the questions are whether the surface is the mapper's (names, parameters, defaults, order, async twins) and
// whether a node sends the router exactly what the mapper sends.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.Ip;
using tik4net.Objects.Ip.Firewall;
using tik4net.Objects.TikSystem;
using tik4net.Testing;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class TikLinkNodeTests
    {
        private static readonly Type[] VerbNodes =
        {
            typeof(TikLinkReadOnlyList<>), typeof(TikLinkDeletableList<>), typeof(TikLinkList<>), typeof(TikLinkOrderedList<>),
            typeof(TikLinkSettableList<>),
            typeof(TikLinkReadOnlySingleton<>), typeof(TikLinkSingleton<>),
        };

        private static readonly Type[] AllNodes = VerbNodes
            .Concat(new[] { typeof(TikLink), typeof(TikLinkMenu), typeof(TikLinkCommand<>), typeof(TikLinkCommand) })
            .ToArray();

        // ── The surface ────────────────────────────────────────────────────────

        [TestMethod]
        public void EachNodeDeclaresExactlyTheVerbsOfTheDesign()
        {
            // No collection verbs, no DeleteAll, no filtered delete: a bulk write is the caller's loop over rows it has
            // loaded. Each verb with its async twin except CreateMerge, which builds an object.
            var expected = new Dictionary<Type, string[]>
            {
                [typeof(TikLinkReadOnlyList<>)] = new[] { "LoadAll", "LoadById", "LoadByName", "LoadList", "LoadSingle", "LoadSingleOrDefault" },
                [typeof(TikLinkDeletableList<>)] = new[] { "Delete", "DeleteById" },
                [typeof(TikLinkList<>)] = new[] { "CreateMerge", "LoadOrCreate", "Save", "SaveListDifferences" },
                [typeof(TikLinkOrderedList<>)] = new[] { "Move", "MoveToEnd" },
                [typeof(TikLinkSettableList<>)] = new[] { "Save" },
                [typeof(TikLinkReadOnlySingleton<>)] = new[] { "LoadSingle" },
                [typeof(TikLinkSingleton<>)] = new[] { "Save" },
            };

            foreach (var node in VerbNodes)
            {
                var names = Verbs(node).Select(m => m.Name).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
                var want = expected[node].SelectMany(n => n == "CreateMerge" ? new[] { n } : new[] { n, n + "Async" })
                    .OrderBy(n => n, StringComparer.Ordinal).ToArray();
                CollectionAssert.AreEqual(want, names, node.Name + ": " + string.Join(", ", names));
            }
        }

        [TestMethod]
        public void EveryVerbHasTheMappersParameters_InTheMappersOrder()
        {
            // The mapper verb of the same name, minus its connection; a singleton's LoadSingle drops the trailing filter.
            var mapper = typeof(TikConnectionExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Concat(typeof(TikConnectionAsyncExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1)
                .ToList();

            var unmatched = new List<string>();
            foreach (var verb in VerbNodes.SelectMany(Verbs))
            {
                string own = Signature(verb.ReturnType, verb.GetParameters());
                bool found = mapper.Where(m => m.Name == verb.Name).Any(m =>
                {
                    var parameters = m.GetParameters().Skip(1).ToArray();
                    if (Signature(m.ReturnType, parameters) == own)
                        return true;
                    return parameters.Length > 0 && parameters[parameters.Length - 1].IsDefined(typeof(ParamArrayAttribute))
                        && Signature(m.ReturnType, parameters.Take(parameters.Length - 1).ToArray()) == own;
                });
                if (!found)
                    unmatched.Add(verb.DeclaringType!.Name + "." + verb.Name + own);
            }

            Assert.AreEqual(0, unmatched.Count, "No mapper verb has these parameters:\n" + string.Join("\n", unmatched));
        }

        [TestMethod]
        public void EveryAsyncTwinIsTheSyncVerbPlusAToken_LastOrBeforeParams()
        {
            foreach (var verb in VerbNodes.SelectMany(Verbs).Where(m => m.Name.EndsWith("Async", StringComparison.Ordinal)))
            {
                var parameters = verb.GetParameters();
                var token = parameters.SingleOrDefault(p => p.ParameterType == typeof(CancellationToken));
                // The token can be left out: by its default, or, where a lambda follows it, by an overload without it.
                if (token == null)
                {
                    Assert.IsTrue(AsyncOverloads(verb).Any(m => WithoutToken(m) == WithoutToken(verb) && m != verb),
                        verb.DeclaringType!.Name + "." + verb + " has no overload with a token");
                    continue;
                }
                bool last = token.Position == parameters.Length - 1;
                bool beforeParams = token.Position == parameters.Length - 2 && parameters[parameters.Length - 1].IsDefined(typeof(ParamArrayAttribute));
                Assert.IsTrue(last || beforeParams, verb.DeclaringType!.Name + "." + verb.Name + ": the token is at " + token.Position);
                Assert.IsTrue(token.HasDefaultValue || AsyncOverloads(verb).Any(m => WithoutToken(m) == WithoutToken(verb) && m != verb),
                    verb + ": the token has no default and no overload does without it");

                var twin = parameters.Where(p => p != token).ToArray();
                string syncName = verb.Name.Substring(0, verb.Name.Length - "Async".Length);
                Assert.IsTrue(Verbs(verb.DeclaringType!.GetGenericTypeDefinition()).Any(m => m.Name == syncName
                        && Signature(typeof(void), m.GetParameters()) == Signature(typeof(void), twin)),
                    verb.DeclaringType.Name + "." + verb.Name + " has no synchronous twin with the same parameters");
            }
        }

        private static IEnumerable<MethodInfo> AsyncOverloads(MethodInfo verb)
            => Verbs(verb.DeclaringType!.GetGenericTypeDefinition()).Where(m => m.Name == verb.Name);

        private static string WithoutToken(MethodInfo verb)
            => Signature(typeof(void), verb.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)).ToArray());

        [TestMethod]
        public void TheOnlyPublicMemberBesidesTheVerbsIsInnerConnection()
        {
            // The connection is InnerConnection, not Connection: a child named Connection (/ip/firewall/connection)
            // must resolve to the child.
            foreach (var node in AllNodes)
            {
                var properties = node.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToArray();
                CollectionAssert.AreEqual(new[] { "InnerConnection" }, properties, node.Name);
                Assert.AreEqual(typeof(ITikConnection), node.GetProperty("InnerConnection")!.PropertyType, node.Name);
            }
        }

        [TestMethod]
        public void TheHierarchyIsTheDesigns()
        {
            Assert.AreEqual(typeof(TikLinkReadOnlyList<>), typeof(TikLinkDeletableList<>).BaseType!.GetGenericTypeDefinition());
            Assert.AreEqual(typeof(TikLinkDeletableList<>), typeof(TikLinkList<>).BaseType!.GetGenericTypeDefinition());
            Assert.AreEqual(typeof(TikLinkList<>), typeof(TikLinkOrderedList<>).BaseType!.GetGenericTypeDefinition());
            Assert.AreEqual(typeof(TikLinkReadOnlyList<>), typeof(TikLinkSettableList<>).BaseType!.GetGenericTypeDefinition());
            Assert.AreEqual(typeof(TikLinkReadOnlySingleton<>), typeof(TikLinkSingleton<>).BaseType!.GetGenericTypeDefinition());
            Assert.IsTrue(typeof(TikLinkMenu).IsAbstract);
            foreach (var leaf in new[] { typeof(TikLink), typeof(TikLinkOrderedList<>), typeof(TikLinkSettableList<>), typeof(TikLinkSingleton<>), typeof(TikLinkCommand<>), typeof(TikLinkCommand) })
                Assert.IsTrue(leaf.IsSealed, leaf.Name);
        }

        [TestMethod]
        public void NoNodeIsEnumerable()
        {
            // list.Where(…) would bind to LINQ-to-objects and download the whole table.
            foreach (var node in AllNodes)
                Assert.IsFalse(typeof(IEnumerable).IsAssignableFrom(node), node.Name);
        }

        [TestMethod]
        public void EveryGenericNodeRequiresANewableEntity()
        {
            foreach (var node in AllNodes.Where(t => t.IsGenericTypeDefinition))
            {
                var parameter = node.GetGenericArguments().Single();
                Assert.AreEqual("TEntity", parameter.Name, node.Name + ": TIK004 keys on the name");
                Assert.IsTrue(parameter.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint), node.Name);
            }
        }

        [TestMethod]
        public void AConstructorRefusesANullConnection()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new TikLink(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkReadOnlyList<Log>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkDeletableList<FirewallConnection>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkList<FirewallAddressList>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkOrderedList<FirewallFilter>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkSettableList<IpService>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkReadOnlySingleton<SystemIdentity>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkSingleton<SystemIdentity>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkCommand<Log>(null!));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkCommand(null!, "/system/reboot", _ => { }, (_, _) => Task.CompletedTask));
            Assert.ThrowsException<ArgumentNullException>(() => new TikLinkToolWolCommand(null!));
        }

        [TestMethod]
        public void LinkIsARootOverTheSameConnection_AndEachOfIsItsShapeOverIt()
        {
            var fake = new TikFakeConnection();

            Assert.AreSame(fake, fake.Link.InnerConnection);
            Assert.AreSame(fake, fake.Link.OfList<FirewallAddressList>().InnerConnection);
            Assert.IsInstanceOfType(fake.Link.OfList<FirewallAddressList>(), typeof(TikLinkList<FirewallAddressList>));
            Assert.IsInstanceOfType(fake.Link.OfOrderedList<FirewallFilter>(), typeof(TikLinkOrderedList<FirewallFilter>));
            Assert.IsInstanceOfType(fake.Link.OfSingle<SystemIdentity>(), typeof(TikLinkSingleton<SystemIdentity>));
            Assert.AreSame(fake, fake.Link.OfSingle<SystemIdentity>().InnerConnection);
            Assert.AreSame(fake, fake.Link.System.Reboot.InnerConnection);
            Assert.AreSame(fake, fake.Link.Tool.Wol.InnerConnection);
        }

        [TestMethod]
        public void AnOfOfTheWrongShapeIsRefusedAtTheCall()
        {
            // The entity's attributes decide the shape; a mismatch is a programming error, refused before anything is sent.
            var fake = new TikFakeConnection();

            StringAssert.Contains(Assert.ThrowsException<InvalidOperationException>(() => fake.Link.OfList<SystemIdentity>()).Message, "OfSingle");
            StringAssert.Contains(Assert.ThrowsException<InvalidOperationException>(() => fake.Link.OfOrderedList<SystemIdentity>()).Message, "OfSingle");
            StringAssert.Contains(Assert.ThrowsException<InvalidOperationException>(() => fake.Link.OfOrderedList<FirewallAddressList>()).Message, "not ordered");
            StringAssert.Contains(Assert.ThrowsException<InvalidOperationException>(() => fake.Link.OfSingle<FirewallAddressList>()).Message, "OfList");
            Assert.AreEqual(0, fake.SentCommands.Count);
        }

        [TestMethod]
        public void ASettableListUpdatesAsTheMapperDoes_AndAnAddIsRefusedAsByTheMapper()
        {
            TikFakeConnection Services() => new TikFakeConnection().WithEntities(new IpService { Port = 8728 }.WithId("*7"))
                .WithNonQuery(rows => rows.First().EndsWith("/set", StringComparison.Ordinal))
                .WithNonQuery(rows => rows.First().EndsWith("/unset", StringComparison.Ordinal));

            var mapperRouter = Services();
            var mapperRow = mapperRouter.LoadById<IpService>("*7");
            mapperRow.Port = 18728;
            mapperRouter.Save(mapperRow);

            var linkRouter = Services();
            var node = linkRouter.Link.Ip.Service;
            var linkRow = node.LoadById("*7");
            linkRow.Port = 18728;
            node.Save(linkRow);

            Assert.AreEqual(Conversation(mapperRouter), Conversation(linkRouter));

            var fresh = new IpService { Port = 1 };
            var viaMapper = Assert.ThrowsException<InvalidOperationException>(() => new TikFakeConnection().Save(fresh));
            var viaLink = Assert.ThrowsException<InvalidOperationException>(() => new TikFakeConnection().Link.Ip.Service.Save(fresh));
            Assert.AreEqual(viaMapper.Message, viaLink.Message);
        }

        // ── What a node sends: the mapper's conversation ───────────────────────

        private const string ListName = "BLACKLIST";

        private static FirewallAddressList Entry(string id, string address, string comment = "")
            => new FirewallAddressList { List = ListName, Address = address, Comment = comment }.WithId(id);

        private static TikFakeConnection Router()
            => new TikFakeConnection()
                .WithEntities(Entry("*1", "10.0.0.1"), Entry("*2", "10.0.0.2", "bad actor"))
                .WithEntities(new FirewallFilter { Chain = "input", Action = FirewallFilter.ActionType.Accept }.WithId("*A"),
                              new FirewallFilter { Chain = "input", Action = FirewallFilter.ActionType.Drop }.WithId("*B"))
                .WithEntities(new SystemIdentity { Name = "lab" })
                .WithNonQuery(rows => rows.First().EndsWith("/set", StringComparison.Ordinal))
                .WithNonQuery(rows => rows.First().EndsWith("/unset", StringComparison.Ordinal))
                .WithNonQuery(rows => rows.First().EndsWith("/remove", StringComparison.Ordinal))
                .WithNonQuery(rows => rows.First().EndsWith("/move", StringComparison.Ordinal))
                .WithScalarResponse(rows => rows.First().EndsWith("/add", StringComparison.Ordinal), "*99");

        private static string Conversation(TikFakeConnection connection)
            => string.Join("\n", connection.SentCommands.Select(rows => string.Join(" ", rows)));

        private static void AssertSameConversation(Func<ITikConnection, object?> viaMapper, Func<TikLink, object?> viaLink)
        {
            var mapperRouter = Router();
            var linkRouter = Router();

            object? expected = viaMapper(mapperRouter);
            object? actual = viaLink(linkRouter.Link);

            Assert.AreNotEqual("", Conversation(mapperRouter), "the mapper sent nothing");
            Assert.AreEqual(Conversation(mapperRouter), Conversation(linkRouter));
            Assert.AreEqual(Rows(expected), Rows(actual));
        }

        private static string Rows(object? result)
        {
            if (result is Task task)
            {
                task.GetAwaiter().GetResult();
                var resultProperty = task.GetType().GetProperty("Result");
                result = resultProperty != null && resultProperty.PropertyType.Name != "VoidTaskResult" ? resultProperty.GetValue(task) : null;
            }
            return result is IEnumerable rows && !(result is string)
                ? string.Join("; ", rows.Cast<object>().Select(Dump))
                : result == null ? "(null)" : Dump(result);
        }

        private static string Dump(object row)
            => string.Join(", ", row.GetType().GetProperties().Select(p => p.Name + "=" + p.GetValue(row)));

        [TestMethod]
        public void Reads()
        {
            AssertSameConversation(c => c.LoadAll<FirewallAddressList>(), l => l.OfList<FirewallAddressList>().LoadAll());
            AssertSameConversation(c => c.LoadList<FirewallAddressList>(), l => l.OfList<FirewallAddressList>().LoadList());
            AssertSameConversation(c => c.LoadList<FirewallAddressList>(a => a.Comment == "bad actor"),
                l => l.OfList<FirewallAddressList>().LoadList(a => a.Comment == "bad actor"));
            AssertSameConversation(c => c.LoadById<FirewallAddressList>("*2"), l => l.OfList<FirewallAddressList>().LoadById("*2"));
            AssertSameConversation(c => c.LoadSingle<FirewallAddressList>(a => a.Address == "10.0.0.1"),
                l => l.OfList<FirewallAddressList>().LoadSingle(a => a.Address == "10.0.0.1"));
            AssertSameConversation(c => c.LoadSingleOrDefault<FirewallAddressList>(a => a.Address == "10.9.9.9"),
                l => l.OfList<FirewallAddressList>().LoadSingleOrDefault(a => a.Address == "10.9.9.9"));
            AssertSameConversation(c => c.LoadSingle<SystemIdentity>(), l => l.System.Identity.LoadSingle());
        }

        [TestMethod]
        public void AsyncReads()
        {
            AssertSameConversation(c => c.LoadAll<FirewallAddressList>(), l => l.Ip.Firewall.AddressList.LoadAllAsync());
            AssertSameConversation(c => c.LoadList<FirewallAddressList>(a => a.Comment == "bad actor"),
                l => l.Ip.Firewall.AddressList.LoadListAsync(a => a.Comment == "bad actor"));
            AssertSameConversation(c => c.LoadById<FirewallAddressList>("*1"), l => l.Ip.Firewall.AddressList.LoadByIdAsync("*1"));
            AssertSameConversation(c => c.LoadSingleOrDefault<FirewallAddressList>(a => a.Address == "10.0.0.2"),
                l => l.Ip.Firewall.AddressList.LoadSingleOrDefaultAsync(a => a.Address == "10.0.0.2"));
            AssertSameConversation(c => c.LoadSingle<SystemIdentity>(), l => l.System.Identity.LoadSingleAsync());
        }

        [TestMethod]
        public void Writes()
        {
            AssertSameConversation(c => { c.Save(new FirewallAddressList { List = ListName, Address = "10.0.0.3" }); return null; },
                l => { l.Ip.Firewall.AddressList.Save(new FirewallAddressList { List = ListName, Address = "10.0.0.3" }); return null; });
            AssertSameConversation(c => { var row = c.LoadById<FirewallAddressList>("*2"); row.Comment = "ok"; c.Save(row); return row; },
                l => { var list = l.Ip.Firewall.AddressList; var row = list.LoadById("*2"); row.Comment = "ok"; list.Save(row); return row; });
            AssertSameConversation(c => { c.Delete(Entry("*1", "10.0.0.1")); return null; },
                l => { new TikLinkDeletableList<FirewallAddressList>(l.InnerConnection).Delete(Entry("*1", "10.0.0.1")); return null; });
            AssertSameConversation(c => { c.DeleteById<FirewallAddressList>("*2"); return null; },
                l => { l.Ip.Firewall.AddressList.DeleteById("*2"); return null; });
            AssertSameConversation(
                c => { var rows = c.LoadAll<FirewallFilter>(); c.Move(rows[1], rows[0]); c.MoveToEnd(rows[0]); return null; },
                l => { var filter = l.Ip.Firewall.Filter; var rows = filter.LoadAll();
                       filter.Move(rows[1], rows[0]); filter.MoveToEnd(rows[0]); return null; });
            AssertSameConversation(c => { var me = c.LoadSingle<SystemIdentity>(); me.Name = "lab2"; c.Save(me); return me; },
                l => { var identity = l.System.Identity; var me = identity.LoadSingle(); me.Name = "lab2"; identity.Save(me); return me; });
            AssertSameConversation(
                c => { var before = c.LoadAll<FirewallAddressList>(); var after = before.Skip(1).ToList(); c.SaveListDifferences(after, before); return null; },
                l => { var list = l.Ip.Firewall.AddressList; var before = list.LoadAll(); var after = before.Skip(1).ToList(); list.SaveListDifferences(after, before); return null; });
        }

        [TestMethod]
        public void AsyncWrites()
        {
            AssertSameConversation(c => { c.Save(new FirewallAddressList { List = ListName, Address = "10.0.0.3" }); return null; },
                l => l.OfList<FirewallAddressList>().SaveAsync(new FirewallAddressList { List = ListName, Address = "10.0.0.3" }));
            AssertSameConversation(c => { c.DeleteById<FirewallAddressList>("*2"); return null; },
                l => l.OfList<FirewallAddressList>().DeleteByIdAsync("*2"));
            AssertSameConversation(
                c => { var rows = c.LoadAll<FirewallFilter>(); c.MoveToEnd(rows[0]); return null; },
                l => { var filter = l.Ip.Firewall.Filter; return filter.MoveToEndAsync(filter.LoadAll()[0]); });
        }

        [TestMethod]
        public void AVerbTheMenuDoesNotOfferIsRefusedAsByTheMapper()
        {
            // Of<T>() is a full list for any entity; the mapper's fail-closed check refuses what the menu lacks.
            var fake = new TikFakeConnection().WithEntities(new FirewallConnection().WithId("*1"));
            var row = fake.Link.OfList<FirewallConnection>().LoadAll().Single();

            var viaMapper = Assert.ThrowsException<InvalidOperationException>(() => fake.Save(row));
            var viaLink = Assert.ThrowsException<InvalidOperationException>(() => fake.Link.OfList<FirewallConnection>().Save(row));
            Assert.AreEqual(viaMapper.Message, viaLink.Message);
        }

        // ── Helpers ─────────────────────────────────────────────────────────────

        private static IEnumerable<MethodInfo> Verbs(Type node)
            => node.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName);

        // A comparable signature in which any generic parameter is "TEntity", so a node's class parameter matches the
        // mapper's method parameter.
        private static string Signature(Type returnType, ParameterInfo[] parameters)
            => Name(returnType) + "(" + string.Join(", ", parameters.Select(p =>
                   (p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "") + Name(p.ParameterType) + " " + p.Name
                   + (p.HasDefaultValue ? " = " + (p.DefaultValue ?? "null") : ""))) + ")";

        private static string Name(Type type)
        {
            if (type.IsGenericParameter)
                return "TEntity";
            if (type.IsArray)
                return Name(type.GetElementType()!) + "[]";
            if (!type.IsGenericType)
                return type.FullName ?? type.Name;
            var definition = type.GetGenericTypeDefinition();
            return definition.FullName + "<" + string.Join(", ", type.GetGenericArguments().Select(Name)) + ">";
        }
    }
}
