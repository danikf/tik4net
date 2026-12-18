// CommandConnectionSetterTests.cs — ITikCommand.Connection is get-only (5.0): a command runs on the connection that
// created it, and there is nothing to assign or to refuse at run time.

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;
using tik4net.Connection;
using tik4net.Testing;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class CommandConnectionSetterTests
    {
        private sealed class MinimalTransport : TikCommandConnectionBase
        {
            protected override void OpenInternal(string host, int port, string user, string password) => SetOpened();
            protected override System.Threading.Tasks.Task OpenInternalAsync(string host, int port, string user, string password,
                System.Threading.CancellationToken cancellationToken = default)
            {
                SetOpened();
                return System.Threading.Tasks.Task.CompletedTask;
            }
            protected override void CloseInternal() => SetClosed();
            protected override IList<TikRecordSentence> RunPrint(TikCommandDescriptor descriptor) => new List<TikRecordSentence>();
            protected override string RunAdd(TikCommandDescriptor descriptor) => "*1";
            protected override void RunNonQuery(TikCommandDescriptor descriptor) { }
        }

        [TestMethod]
        public void TheContractHasNoConnectionSetter()
        {
            var property = typeof(ITikCommand).GetProperty(nameof(ITikCommand.Connection))!;
            Assert.IsNull(property.SetMethod, "ITikCommand.Connection is get-only");
        }

        [TestMethod]
        public void EveryCommandRunsOnTheConnectionThatCreatedIt()
        {
            using var api = new ApiConnection(false);
            Assert.AreSame(api, api.CreateCommand("/system/identity/print").Connection);

            var transport = new MinimalTransport();
            Assert.AreSame(transport, transport.CreateCommand("/system/identity/print").Connection);

            var fake = new TikFakeConnection();
            Assert.AreSame(fake, fake.CreateCommand("/system/identity/print").Connection);
        }

        [TestMethod]
        public void NoCommandClassOffersAPublicSetter()
        {
            foreach (var command in new ITikCommand[]
            {
                new ApiConnection(false).CreateCommand("/x"), new MinimalTransport().CreateCommand("/x"),
                new TikFakeConnection().CreateCommand("/x"),
            })
            {
                var property = command.GetType().GetProperty(nameof(ITikCommand.Connection))!;
                Assert.IsFalse(property.SetMethod?.IsPublic ?? false, command.GetType().Name);
            }
        }
    }
}
