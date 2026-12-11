using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StegoText;

public enum AiProvider { Gemini, Groq, Local }

public sealed record AiSettings(AiProvider Provider, string ApiKey, string Model)
{
    public static string DefaultModel(AiProvider provider) => provider switch
    {
        AiProvider.Gemini => "gemini-3.5-flash-lite",
        AiProvider.Groq => "openai/gpt-oss-120b",
        _ => ""
    };

    public void Validate()
    {
        if (Provider == AiProvider.Local) return;
        if (ApiKey.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > 127))
            throw new ArgumentException("Ключ содержит пробелы или посторонние символы. Вставьте только API-ключ.");
        if (!Regex.IsMatch(Model, @"^[a-zA-Z0-9][a-zA-Z0-9._/-]{0,150}$"))
            throw new ArgumentException("Укажите идентификатор модели, например " + DefaultModel(Provider));
    }

    public static AiSettings Resolve(AiSettings input)
    {
        if (input.Provider == AiProvider.Local) return input;
        string name = input.Provider.ToString();
        string key = input.ApiKey.Trim();
        string model = input.Model.Trim();
        // An explicitly entered key/model takes priority over external configuration.
        if (key.Length > 0) { var explicitSettings = input with { ApiKey = key, Model = model }; explicitSettings.Validate(); return explicitSettings; }
        key = Environment.GetEnvironmentVariable(name.ToUpperInvariant() + "_API_KEY")?.Trim() ?? "";
        string? configuredModel = Environment.GetEnvironmentVariable(name.ToUpperInvariant() + "_MODEL");
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "UserSecrets", "StegoText-Groq-2026-8a5c7e91", "secrets.json");
        if (key.Length == 0 && File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions {
                    AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                string? Read(string field)
                {
                    var root = doc.RootElement;
                    if (root.TryGetProperty(name + ":" + field, out var value)) return value.GetString();
                    if (root.TryGetProperty(name, out var group) && group.TryGetProperty(field, out value)) return value.GetString();
                    return null;
                }
                key = Read("ApiKey")?.Trim() ?? "";
                configuredModel ??= Read("Model");
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException or UnauthorizedAccessException)
            { throw new InvalidOperationException("Не удалось прочитать User Secrets. Исправьте JSON или введите ключ в окне «Настройки AI»."); }
        }
        if (!string.IsNullOrWhiteSpace(configuredModel) && model == DefaultModel(input.Provider)) model = configuredModel.Trim();
        var result = input with { ApiKey = key, Model = model };
        result.Validate();
        return result;
    }
}
