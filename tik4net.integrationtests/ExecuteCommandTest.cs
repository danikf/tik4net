using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;

namespace tik4net.integrationtests
{
    /// <summary>
    /// <c>/execute</c>: a script's output returned exactly as the router wrote it, and a background job's id. WinBox native
    /// has no window that runs script text, so it is Inconclusive there (the path is not mapped).
    /// </summary>
    [TestClass]
    [SafeInParallelLegs]
    public class ExecuteCommandTest : TestBase
    {
        // Each line is something a reader of the output could take for something else: a record, an error, a number.
        private const string Script =
            ":put \"a\"; :put \".id=*1;name=x\"; :put \"failure: q\\\"b\"; :put (1+1); :error \"t4n-boom\"";

        private const string Output = "a\r\n.id=*1;name=x\r\nfailure: q\"b\r\n2\r\nt4n-boom (:error; line 1)";

        [TestMethod]
        public void ExecuteScriptReturnsTheOutputExactly()
        {
            EnsureMinRouterOsVersion(7, "/execute as-string");
            string output = null;
            SkipIfWinboxNativeCannot("/execute", () => output = Connection.ExecuteScript(Script));

            Assert.AreEqual(Output, output);
            Assert.AreEqual(Output, Connection.ExecuteScriptAsync(Script).GetAwaiter().GetResult());
            Assert.AreEqual(Output, Connection.Link.Execute.Run(Script));
        }

        [TestMethod]
        public void ExecuteScriptReturnsALongOutputWhole()
        {
            EnsureMinRouterOsVersion(7, "/execute as-string");
            string output = null;
            SkipIfWinboxNativeCannot("/execute", () =>
                output = Connection.ExecuteScript(":for i from=1 to=300 do={ :put (\"t4n-line-\" . $i) }"));

            var lines = output.Split(new[] { "\r\n" }, StringSplitOptions.None);
            Assert.AreEqual(300, lines.Length);
            Assert.AreEqual("t4n-line-1", lines.First());
            Assert.AreEqual("t4n-line-300", lines.Last());
        }

        [TestMethod]
        public void ExecuteScriptWithNoOutputReturnsEmpty()
        {
            EnsureMinRouterOsVersion(7, "/execute as-string");
            string output = null;
            SkipIfWinboxNativeCannot("/execute", () => output = Connection.ExecuteScript(":local x 1"));

            Assert.AreEqual(string.Empty, output);
        }

        [TestMethod]
        public void StartScriptReturnsTheJobId()
        {
            string job = null;
            SkipIfWinboxNativeCannot("/execute", () => job = Connection.StartScript(":delay 1s"));

            StringAssert.StartsWith(job, "*");
            StringAssert.StartsWith(Connection.Link.Execute.Start(":delay 1s"), "*");
        }
    }
}
