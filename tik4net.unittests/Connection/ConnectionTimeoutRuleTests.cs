// ConnectionTimeoutRuleTests.cs — a connection timeout is positive, or Timeout.InfiniteTimeSpan (CC23).
//
// The rule is HttpClient.Timeout's and the command layer's (CancelAndJoin, ExecuteListUntilDone): zero does not mean
// "no bound", and a span the millisecond count cannot hold is refused rather than clamped, so the getter returns what was
// set. Checked on the connection, on the setup, on the fake and in a connection string.

using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;
using tik4net.Testing;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class ConnectionTimeoutRuleTests
    {
        private static readonly TimeSpan[] Refused =
        {
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(-2),
            TimeSpan.FromSeconds(-1),
            TimeSpan.FromMilliseconds(int.MaxValue + 1.0),
            TimeSpan.MaxValue,
            TimeSpan.MinValue,
        };

        private static readonly TimeSpan[] Accepted =
        {
            Timeout.InfiniteTimeSpan,
            TimeSpan.FromMilliseconds(1),
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMilliseconds(int.MaxValue),
        };

        private static IEnumerable<(string, Action<TimeSpan>, Func<TimeSpan>)> Targets()
        {
            foreach (TikConnectionType type in new[] { TikConnectionType.Api, TikConnectionType.Telnet, TikConnectionType.Rest, TikConnectionType.WinboxNative })
            {
                var c = TikConnectionRegistry.Create(type);
                yield return (type + ".ConnectTimeout", v => c.ConnectTimeout = v, () => c.ConnectTimeout);
                yield return (type + ".ReceiveTimeout", v => c.ReceiveTimeout = v, () => c.ReceiveTimeout);
                yield return (type + ".SendTimeout", v => c.SendTimeout = v, () => c.SendTimeout);
            }
            var s = new TikConnectionSetup("192.168.4.1", "admin", "");
            yield return ("setup.ConnectTimeout", v => s.ConnectTimeout = v, () => s.ConnectTimeout);
            yield return ("setup.ReceiveTimeout", v => s.ReceiveTimeout = v, () => s.ReceiveTimeout);
            yield return ("setup.SendTimeout", v => s.SendTimeout = v, () => s.SendTimeout);
            var f = new TikFakeConnection();
            yield return ("fake.ConnectTimeout", v => f.ConnectTimeout = v, () => f.ConnectTimeout);
            yield return ("fake.ReceiveTimeout", v => f.ReceiveTimeout = v, () => f.ReceiveTimeout);
            yield return ("fake.SendTimeout", v => f.SendTimeout = v, () => f.SendTimeout);
        }

        [TestMethod]
        public void ZeroNegativeAndTooLongAreRefused()
        {
            foreach (var (name, set, get) in Targets())
                foreach (var value in Refused)
                {
                    var before = get();
                    Assert.ThrowsException<ArgumentOutOfRangeException>(() => set(value), name + " = " + value);
                    Assert.AreEqual(before, get(), name + ": a refused value changed the setting");
                }
        }

        [TestMethod]
        public void AnAcceptedValueReadsBackAsSet()
        {
            foreach (var (name, set, get) in Targets())
                foreach (var value in Accepted)
                {
                    set(value);
                    Assert.AreEqual(value, get(), name + " = " + value);
                }
        }

        [TestMethod]
        public void TheFakeDefaultsMatchTheTransports()
        {
            var fake = new TikFakeConnection();
            var real = TikConnectionRegistry.Create(TikConnectionType.Api);
            Assert.AreEqual(real.ConnectTimeout, fake.ConnectTimeout);
            Assert.AreEqual(real.ReceiveTimeout, fake.ReceiveTimeout);
            Assert.AreEqual(real.SendTimeout, fake.SendTimeout);
        }

        [TestMethod]
        public void AConnectionStringSaysInfiniteAndRefusesZero()
        {
            var setup = TikConnectionSetup.FromConnectionString("host=192.168.4.1;user=admin;connectTimeout=infinite;receiveTimeout=2");
            Assert.AreEqual(Timeout.InfiniteTimeSpan, setup.ConnectTimeout);
            Assert.AreEqual(TimeSpan.FromSeconds(2), setup.ReceiveTimeout);

            foreach (var bad in new[] { "0", "00:00:00", "-1" })
                Assert.ThrowsException<ArgumentException>(
                    () => TikConnectionSetup.FromConnectionString("host=192.168.4.1;user=admin;receiveTimeout=" + bad), bad);
        }
    }
}
