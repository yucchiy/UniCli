using System.Linq;
using System.Threading;
using NUnit.Framework;
using UniCli.Protocol;
using UniCli.Server.Editor.Handlers;
using UnityEditor;
using UnityEngine;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class GetMenuItemsHandlerTests
    {
        // "CONTEXT/<type>/" items only show in the context menu of that component type, so these
        // never appear in the Editor's menus.
        private const string MenuRoot = "CONTEXT/UniCliMenuListTestFixture";

        [Test]
        public void ExecuteAsync_MethodWithSeveralMenuItems_ListsEveryPath()
        {
            var response = Execute(new GetMenuItemsRequest { filterText = MenuRoot, filterType = "startswith" });

            var paths = response.items.Select(i => i.path).ToArray();
            Assert.That(paths, Is.EquivalentTo(new[] { MenuRoot + "/First", MenuRoot + "/Second" }));
        }

        [Test]
        public void ExecuteAsync_MaxCount_TrimsItemsFromOneMethod()
        {
            var response = Execute(new GetMenuItemsRequest { filterText = MenuRoot, filterType = "startswith", maxCount = 1 });

            Assert.That(response.items.Length, Is.EqualTo(1));
            Assert.That(response.filteredCount, Is.EqualTo(1));
            Assert.That(response.totalCount, Is.GreaterThanOrEqualTo(2));
        }

        private static GetMenuItemsResponse Execute(GetMenuItemsRequest request)
        {
            var result = ((ICommandHandler)new GetMenuItemsHandler()).ExecuteAsync(
                new CommandRequest
                {
                    command = "Menu.List",
                    data = JsonUtility.ToJson(request),
                    format = "json"
                },
                CancellationToken.None).GetAwaiter().GetResult();

            return (GetMenuItemsResponse)result;
        }

        private static class MultiMenuItemFixture
        {
            [MenuItem(MenuRoot + "/First")]
            [MenuItem(MenuRoot + "/Second")]
            private static void Run()
            {
            }
        }
    }
}
