// generated 5.1 (entity-generator skill): the List / Add round trip of /iot/mqtt/brokers.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Iot;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class MqttBrokerTest : TestBase
    {
        [TestMethod]
        public void ListMqttBrokersWillNotFail()
        {
            EnsureCommandAvailable("/iot/mqtt/brokers");
            EnsureRouterOsHas<MqttBroker>();
            var list = Connection.LoadAll<MqttBroker>();
            Assert.IsNotNull(list);
        }
    }
}
