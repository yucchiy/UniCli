using NUnit.Framework;
using UniCli.Server.Editor.Eval;
using UniCli.Server.Editor.Handlers;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class EvalHandlerTests
    {
        [Test]
        public void Compile_ValidSource_ReturnsLoadableAssembly()
        {
            var assembly = EvalCompiler.Compile(
                "EvalCompilerTests_Valid",
                "public static class EvalCompilerTests_Valid { public static string Run() => UnityEngine.Application.unityVersion; }");

            var result = assembly.GetType("EvalCompilerTests_Valid").GetMethod("Run").Invoke(null, null);

            Assert.That(result, Is.EqualTo(UnityEngine.Application.unityVersion));
        }

        [Test]
        public void Compile_SameNameTwice_LoadsTheNewCode()
        {
            const string template = "public static class EvalCompilerTests_Repeat { public static int Run() => VALUE; }";

            var first = EvalCompiler.Compile("EvalCompilerTests_Repeat", template.Replace("VALUE", "1"));
            var second = EvalCompiler.Compile("EvalCompilerTests_Repeat", template.Replace("VALUE", "2"));

            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.GetType("EvalCompilerTests_Repeat").GetMethod("Run").Invoke(null, null), Is.EqualTo(2));
        }

        [Test]
        public void Compile_InvalidSource_ThrowsCompileError()
        {
            var ex = Assert.Throws<CommandFailedException>(() =>
                EvalCompiler.Compile("EvalCompilerTests_Invalid", "public static class X { static void M() { undefinedSymbol(); } }"));

            Assert.That(ex.Message, Does.StartWith("Compilation failed with 1 error"));
            Assert.That(((EvalResponse)ex.ResponseData).ResultType, Is.EqualTo("CompileError"));
            Assert.That(((EvalResponse)ex.ResponseData).ResultRaw, Does.Contain("CS0103"));
        }
    }
}
