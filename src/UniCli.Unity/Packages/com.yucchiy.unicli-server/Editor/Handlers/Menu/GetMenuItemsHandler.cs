using System.Threading;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;

namespace UniCli.Server.Editor.Handlers
{
    public sealed class GetMenuItemsHandler : CommandHandler<GetMenuItemsRequest, GetMenuItemsResponse>
    {
        public override string CommandName => "Menu.List";
        public override string Description => "List available Unity Editor menu items with filtering";

        protected override ValueTask<GetMenuItemsResponse> ExecuteAsync(GetMenuItemsRequest request, CancellationToken cancellationToken)
        {
            var methods = TypeCache.GetMethodsWithAttribute<MenuItem>();
            var items = new List<MenuItemInfo>();

            foreach (var method in methods)
            {
                // A method can carry several [MenuItem] attributes; GetCustomAttribute<T>() throws for those.
                foreach (var attr in method.GetCustomAttributes<MenuItem>())
                {
                    if (attr.validate) continue;

                    var path = attr.menuItem;
                    if (!MatchesFilter(path, request)) continue;

                    items.Add(new MenuItemInfo
                    {
                        path = path,
                        priority = attr.priority,
                        methodName = method.Name,
                        typeName = method.DeclaringType?.FullName ?? ""
                    });
                }

                if (request.maxCount > 0 && items.Count >= request.maxCount)
                    break;
            }

            if (request.maxCount > 0 && items.Count > request.maxCount)
                items.RemoveRange(request.maxCount, items.Count - request.maxCount);

            items.Sort((a, b) => string.Compare(a.path, b.path, StringComparison.Ordinal));

            return new ValueTask<GetMenuItemsResponse>(new GetMenuItemsResponse
            {
                items = items.ToArray(),
                totalCount = methods.Count,
                filteredCount = items.Count
            });
        }

        private static bool MatchesFilter(string path, GetMenuItemsRequest request)
        {
            if (string.IsNullOrEmpty(request.filterText))
                return true;

            return request.filterType switch
            {
                "startswith" => path.StartsWith(request.filterText, StringComparison.OrdinalIgnoreCase),
                "exact" => path.Equals(request.filterText, StringComparison.OrdinalIgnoreCase),
                _ => path.Contains(request.filterText, StringComparison.OrdinalIgnoreCase)
            };
        }
    }

    [Serializable]
    public class GetMenuItemsRequest
    {
        public string filterText = "";
        public string filterType = "contains";
        public int maxCount = 200;
    }

    [Serializable]
    public class GetMenuItemsResponse
    {
        public MenuItemInfo[] items;
        public int totalCount;
        public int filteredCount;
    }

    [Serializable]
    public class MenuItemInfo
    {
        public string path;
        public int priority;
        public string methodName;
        public string typeName;
    }
}
