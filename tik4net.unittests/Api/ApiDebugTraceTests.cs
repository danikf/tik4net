#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;

namespace tik4net.unittests.Api
{
    /// <summary>
    /// <see cref="ITikConnection.DebugEnabled"/> writes one <see cref="Trace"/> line per word, in the shipped (Release)
    /// build too, and leaves the login credential out. It wrote through <c>Debug.WriteLine</c>, which is compiled out of a
    /// Release build — so the option did nothing in the package — and the line carried the login password.
    /// </summary>
    /// <remarks>Run under <c>-c Release</c> to see the first half: in Debug, Debug and Trace share their listeners.</remarks>
    [TestClass]
    [DoNotParallelize]   // a fake peer answers within a receive timeout; Trace.Listeners is process-wide
    public class ApiDebugTraceTests
    {
        private const string TestPassword = "s3cr3t-pass";

        private sealed class Collector : TraceListener
        {
            public readonly List<string> Lines = new List<string>();
            public override void Write(string? message) { lock (Lines) Lines.Add(message ?? ""); }
            public override void WriteLine(string? message) { lock (Lines) Lines.Add(message ?? ""); }
        }

        private static Task RunOneCommandRouter(FakeRouterServer server)
            => Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence();                       // login
                server.WriteSentence("!done");
                server.ReadSentence();                       // the command
                server.WriteSentence("!re", "=name=MikroTik");
                server.WriteSentence("!done");
                server.ReadSentence();                       // /quit
                server.WriteSentence("!fatal", "=message=session terminated on request");
            });

        [TestMethod]
        public void DebugEnabled_WritesEveryWordToTrace_WithoutTheLoginPassword()
        {
            using var server = new FakeRouterServer();
            var serverTask = RunOneCommandRouter(server);
            var collector = new Collector();
            Trace.Listeners.Add(collector);
            try
            {
                using (var connection = new ApiConnection(false))
                {
                    connection.DebugEnabled = true;
                    connection.Open("127.0.0.1", server.Port, "admin", TestPassword);
                    connection.CreateCommand("/system/identity/print").ExecuteList().ToList();
                    connection.Close();
                }
                Assert.IsTrue(serverTask.Wait(10000));
            }
            finally
            {
                Trace.Listeners.Remove(collector);
            }

            List<string> lines;
            lock (collector.Lines) lines = collector.Lines.ToList();
            CollectionAssert.Contains(lines, "API>> /system/identity/print", string.Join(Environment.NewLine, lines));
            CollectionAssert.Contains(lines, "API<< =name=MikroTik", string.Join(Environment.NewLine, lines));
            CollectionAssert.Contains(lines, "API>> =password=<redacted>", string.Join(Environment.NewLine, lines));
            Assert.IsFalse(lines.Any(l => l.Contains(TestPassword)), string.Join(Environment.NewLine, lines));
        }

        [TestMethod]
        public void DebugDisabled_WritesNothing()
        {
            using var server = new FakeRouterServer();
            var serverTask = RunOneCommandRouter(server);
            var collector = new Collector();
            Trace.Listeners.Add(collector);
            try
            {
                using (var connection = new ApiConnection(false))
                {
                    connection.DebugEnabled = false;
                    connection.Open("127.0.0.1", server.Port, "admin", TestPassword);
                    connection.CreateCommand("/system/identity/print").ExecuteList().ToList();
                    connection.Close();
                }
                Assert.IsTrue(serverTask.Wait(10000));
            }
            finally
            {
                Trace.Listeners.Remove(collector);
            }

            lock (collector.Lines)
                Assert.IsFalse(collector.Lines.Any(l => l.StartsWith("API")), string.Join(Environment.NewLine, collector.Lines));
        }
    }
}
