using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;
using tik4net.Objects.Interface;
using tik4net.Objects;
using tik4net.Connection;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.LegIndependent)]
    public class ApiSslTest : LockedTestBase
    {
        private ITikConnection _connection;

        protected ITikConnection Connection
        {
            get { return _connection; }
        }

        [TestInitialize]
        public void Init()
        {
            _connection = TikConnectionRegistry.Create(TikConnectionType.ApiSsl);
            TestBase.ApplyLabPolicy(_connection);   // the lab CHR's certificate is self-signed
            _connection.Open(LabConfig.Get("host"), LabConfig.Get("user"),
                LabConfig.Get("pass"));
        }

        [TestCleanup]
        public void Cleanup()
        {
            _connection.Dispose();
        }

        // (SSL open is already proven by Init() and by ConnectionTest.OpenSslConnectionWillNotFail;
        //  this class keeps a real SSL workload below.)

        [TestMethod]
        public void ListAllInterfaceWillNotFail()
        {
            var list = Connection.LoadAll<Interface>();
            Assert.IsNotNull(list);
        }
    }
}
