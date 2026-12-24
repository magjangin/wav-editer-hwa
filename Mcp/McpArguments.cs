using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerRenameAvalonia.Mcp;

/// <summary>
/// 도구를 실행하기 전에 도구 정의(inputSchema)에 적은 대로 인자를 확인한다.
/// 틀린 이름이나 값을 조용히 기본값으로 바꾸면, 예를 들어 replace_text를 replaceText로 잘못 적었을 때
/// 빈 글자로 바꾸라는 뜻이 되어 실제 파일 이름에서 그 글자가 지워진다.
/// </summary>
internal static class McpArguments
{
    /// <summary>문제가 있으면 알릴 문구, 없으면 null.</summary>
    public static string? FindError(JsonNode? inputSchema, JsonObject args)
    {
        if (inputSchema?["properties"] is not JsonObject properties) return null;

        foreach (var required in inputSchema["required"] as JsonArray ?? [])
        {
            string name = required!.GetValue<string>();
            if (args[name] is null) return $"{name} 인자가 필요합니다.";
        }

        foreach (var (name, value) in args)
        {
            if (properties[name] is not JsonObject rule)
                return $"알 수 없는 인자입니다: {name} (쓸 수 있는 인자: {string.Join(", ", properties.Select(p => p.Key))})";
            if (value is null) continue; // null은 생략한 것과 같다

            string type = rule["type"]?.GetValue<string>() ?? string.Empty;
            bool matches = type switch
            {
                "string" => value.GetValueKind() == JsonValueKind.String,
                "boolean" => value.GetValueKind() is JsonValueKind.True or JsonValueKind.False
                             || (value.GetValueKind() == JsonValueKind.String && bool.TryParse(value.GetValue<string>(), out _)),
                "object" => value is JsonObject,
                _ => true
            };
            if (!matches)
                return $"{name} 인자는 {type switch { "string" => "글자", "boolean" => "true 또는 false", _ => "객체" }}여야 합니다.";

            if (rule["enum"] is JsonArray choices)
            {
                var names = choices.Select(c => c!.GetValue<string>()).ToArray();
                if (!names.Contains(value.GetValue<string>(), StringComparer.OrdinalIgnoreCase))
                    return $"{name} 인자는 {string.Join(", ", names)} 가운데 하나여야 합니다.";
            }
        }
        return null;
    }
}
