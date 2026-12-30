using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace Foundation.Mcp;

/// <summary>
/// O esquema da saída de cada ferramenta casado com o que ela manda. O servidor tira os nulos da
/// resposta (<see cref="McpServer.JsonOptions"/>, para a saída ficar enxuta), mas o esquema gerado do
/// tipo de retorno exige toda propriedade do record, inclusive as que podem ser nulas. Cliente que
/// confere a saída (o Claude Code confere) recusava a resposta inteira por um campo vazio que faltou.
/// Aqui, propriedade que aceita nulo deixa de ser obrigatória, em todo objeto do esquema.
/// </summary>
internal sealed class McpOutputSchemas : IPostConfigureOptions<McpServerOptions>
{
    public void PostConfigure(string? name, McpServerOptions options)
    {
        foreach (var tool in options.ToolCollection ?? [])
        {
            if (tool.ProtocolTool.OutputSchema is { } schema)
            {
                tool.ProtocolTool.OutputSchema = AllowOmittedNulls(schema);
            }
        }
    }

    internal static JsonElement AllowOmittedNulls(JsonElement schema)
    {
        var root = JsonNode.Parse(schema.GetRawText());
        Visit(root);
        return JsonSerializer.SerializeToElement(root);
    }

    private static void Visit(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["properties"] is JsonObject properties && obj["required"] is JsonArray required)
                {
                    var keep = required
                        .Select(item => item?.GetValue<string>())
                        .Where(property => property is not null && !(properties[property] is JsonObject definition && AcceptsNull(definition)))
                        .Select(property => (JsonNode?)JsonValue.Create(property))
                        .ToArray();
                    obj["required"] = new JsonArray(keep);
                }

                foreach (var (_, child) in obj.ToList())
                {
                    Visit(child);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Visit(item);
                }

                break;
        }
    }

    private static bool AcceptsNull(JsonObject definition) =>
        definition["type"] switch
        {
            JsonValue value => value.GetValue<string>() == "null",
            JsonArray types => types.Any(type => type?.GetValue<string>() == "null"),
            _ => (definition["anyOf"] ?? definition["oneOf"]) is JsonArray options
                && options.Any(option => option is JsonObject branch && AcceptsNull(branch)),
        };
}
