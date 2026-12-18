using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UniCli.Protocol;

namespace UniCli.Client;

/// <summary>
/// Rejects parameters the command's request type does not declare. The server deserializes requests
/// with JsonUtility, which silently drops unknown fields, so a typo would otherwise run the command
/// with default values.
/// </summary>
internal static class RequestParameterValidator
{
    /// <summary>
    /// Validates <c>--key value</c> arguments. Keys are matched case-insensitively because
    /// <see cref="ArgumentParser.BuildJsonFromKeyValues"/> rewrites them to the declared field name.
    /// </summary>
    public static string? ValidateKeyValueArgs(
        string commandName, IEnumerable<string> keys, CommandFieldInfo[] fields)
    {
        var unknown = keys
            .Where(key => !fields.Any(f => f.name.Equals(key, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        return unknown.Length == 0 ? null : BuildMessage(commandName, unknown, fields, "--");
    }

    /// <summary>
    /// Validates the top-level keys of a JSON request. Keys are matched case-sensitively because
    /// JsonUtility ignores a key whose case differs from the field name.
    /// Returns null when the data is empty or not a JSON object, leaving that to the server.
    /// </summary>
    public static string? ValidateJson(string commandName, string json, CommandFieldInfo[] fields)
    {
        if (!TryGetTopLevelKeys(json, out var keys))
            return null;

        var unknown = keys
            .Where(key => !fields.Any(f => f.name.Equals(key, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return unknown.Length == 0 ? null : BuildMessage(commandName, unknown, fields, "");
    }

    internal static bool TryGetTopLevelKeys(string json, out string[] keys)
    {
        keys = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            keys = document.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string BuildMessage(
        string commandName, IReadOnlyList<string> unknown, CommandFieldInfo[] fields, string prefix)
    {
        var lines = new List<string>
        {
            unknown.Count == 1
                ? $"Unknown parameter '{prefix}{unknown[0]}' for command '{commandName}'."
                : $"Unknown parameters {string.Join(", ", unknown.Select(k => $"'{prefix}{k}'"))} for command '{commandName}'."
        };

        foreach (var key in unknown)
        {
            var caseMatch = fields.FirstOrDefault(f => f.name.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (caseMatch != null)
                lines.Add($"  '{key}' differs only in case: did you mean '{prefix}{caseMatch.name}'?");
        }

        lines.Add(fields.Length == 0
            ? "  This command takes no parameters."
            : $"  Available parameters: {string.Join(", ", fields.Select(f => f.name))}");
        lines.Add($"  Run 'unicli exec {commandName} --help' for details.");

        return string.Join("\n", lines);
    }
}
