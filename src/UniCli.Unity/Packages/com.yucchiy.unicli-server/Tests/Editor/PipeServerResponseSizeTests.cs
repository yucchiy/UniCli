using NUnit.Framework;
using UniCli.Protocol;
using UnityEngine;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class PipeServerResponseSizeTests
    {
        private static CommandResponse CreateResponse(string data) => new CommandResponse
        {
            success = true,
            message = "Command 'Compile' succeeded",
            data = data,
            format = "json",
            serverVersion = "1.0.0"
        };

        [Test]
        public void SerializeResponse_WithinLimit_SendsResponseAsIs()
        {
            var response = CreateResponse("{\"warnings\":[]}");

            var json = PipeServer.SerializeResponse("Compile", response, 1024);

            Assert.AreEqual(JsonUtility.ToJson(response), json);
        }

        [Test]
        public void SerializeResponse_OverLimit_SendsErrorThatNamesSizeAndRemedy()
        {
            var response = CreateResponse(new string('x', 4096));

            var json = PipeServer.SerializeResponse("Compile", response, 1024);
            var sent = JsonUtility.FromJson<CommandResponse>(json);

            Assert.IsFalse(sent.success);
            Assert.IsTrue(string.IsNullOrEmpty(sent.data));
            StringAssert.Contains("'Compile'", sent.message);
            StringAssert.Contains("1024-byte limit", sent.message);
            StringAssert.Contains("--help", sent.message);
            StringAssert.Contains("The command itself succeeded", sent.message);
            Assert.AreEqual("1.0.0", sent.serverVersion);
            Assert.LessOrEqual(System.Text.Encoding.UTF8.GetByteCount(json), 1024);
        }
    }
}
