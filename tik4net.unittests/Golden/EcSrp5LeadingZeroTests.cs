#nullable enable

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Crypto;

namespace tik4net.unittests.Golden
{
    /// <summary>
    /// Two WinBox logins RouterOS 6.49.21 accepted, whose EC-SRP5 numbers start with a zero byte: the router hashes such
    /// a number without it (<see cref="EcSrp5.Unpadded"/>), and a client that hashes the padded 32 bytes is refused.
    /// </summary>
    /// <remarks>
    /// Recorded from the router, because a round trip against our own server half cannot see this: both halves share the
    /// hashing, so they agree on the wrong value. The users were throwaway lab users, each with its name as its password.
    /// </remarks>
    [TestClass]
    public class EcSrp5LeadingZeroTests
    {
        [TestMethod]
        // The validator's candidate x (EcSrp5.Redp1) starts with 0x00: a property of the user's salt and password, so
        // every login of that user hits it.
        [DataRow("t4nq9d857367b2",
            "8C6B7BDCCB213EFB3E3BEA01255BFAA119E9DC1DCB5930E9CF169D57DB10F3A5",
            "239A5E227EF7DD297AD26AE920C09135FB9A177AB5A39B8597F07D26968DCCDC01DBA3C20D59A7C3F91E2215E26C4FE11D",
            "793059D46476E4973D254F254AD73CD714B4248D4975A96B3A1C18C0CD66A52E",
            "EA753EB5C015AA924D8B78C0B9E16D5096A7868E5D66697A1188F8FF0F94B97E",
            DisplayName = "the validator's candidate")]
        // The shared secret z starts with 0x00: a property of the two ephemeral keys, so of one login.
        [DataRow("t4nq4748322773",
            "1C8AE8358F2FB6340F88783F04917D86E4BC3CAC01C3DAFE8B043D038BFAD494",
            "27B3FB45CD887224AC8B4DE3115F894A76BB2DE325A40D4EDD8FDBDE9A60144600F9127DB9D9CD778037C6148D7334EEB7",
            "D4D5837FBAD132C07656BFB4E74FA2047A96969C1331B4CB8F84AF4040FDA92C",
            "633D3216F03701794601346316A2BF5085784FBF323E5C4BAD2DE8072B092ABD",
            DisplayName = "the shared secret")]
        public void ALoginWhoseNumberStartsWithAZeroByte_IsTheOneTheRouterAccepted(
            string user, string privateKey, string challenge, string clientConfirmation, string routerConfirmation)
        {
            EcSrp5Proof proof = new EcSrp5Client(user, Bytes(privateKey)).Answer(Bytes(challenge), user, user);

            Assert.AreEqual(clientConfirmation, Hex(proof.ClientConfirmation), "what the router accepted");
            Assert.AreEqual(routerConfirmation, Hex(proof.ExpectedServerConfirmation), "what the router answered");
        }

        [TestMethod]
        [DataRow("00000102", "0102")]
        [DataRow("01000200", "01000200")]
        [DataRow("0000", "")]
        public void Unpadded_DropsTheLeadingZeroBytesOnly(string padded, string expected)
            => Assert.AreEqual(expected, Hex(EcSrp5.Unpadded(Bytes(padded))));

        private static byte[] Bytes(string hex)
            => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(2 * i, 2), 16)).ToArray();

        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");
    }
}
