using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
namespace StegoText;

public static class AiGenerator
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(75) };
    private static string? CheckSentence(string? text, char ending, out string reason)
    {
        string s = (text ?? "").Trim().TrimEnd('.', '!', '?').Trim();
        reason = "";
        if (s.Length == 0 || s.IndexOfAny(new[]{'.','!','?'}) >= 0 || s.Any(char.IsDigit) || s.Contains('\n') || s.Contains('\r'))
        { reason = "Нужно одно предложение без цифр и внутренних точек"; return null; }
        if (!System.Text.RegularExpressions.Regex.IsMatch(s, "^[А-Яа-яЁё ,;:«»„“”\"()–—-]+$"))
        { reason = "Используй только русские слова и обычную пунктуацию"; return null; }
        if (System.Text.RegularExpressions.Regex.IsMatch(s, @"([А-Яа-яЁё])\1{2,}", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        { reason = "Искусственное повторение букв"; return null; }
        var words = System.Text.RegularExpressions.Regex.Matches(s, @"[А-Яа-яЁё]+").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).ToArray();
        if (words.Length < 7 || words.Length > 40)
        { reason = $"Получено {words.Length} слов; нужно 7–40"; return null; }
        string anchor = StoryBank.LongestWord(s);
        if (char.ToUpperInvariant(anchor[^1]) != ending)
        { reason = $"Первое самое длинное слово «{anchor}» оканчивается на {char.ToUpperInvariant(anchor[^1])}, нужно {ending}"; return null; }
        return s;
    }

    public sealed record GenerationResult(string Text, int AiCount, int Total, string? Note);

    private static Dictionary<int, string> ReadLines(string content, int[] pending)
    {
        content = content.Trim();
        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !s.StartsWith("```")).ToArray();
        var parsed = new Dictionary<int, string>();
        foreach (string line in lines)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line, @"^\s*\**(\d{1,3})\s*[:.)–-]\**\s*(.+)$");
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out int position) || !pending.Contains(position - 1) || !parsed.TryAdd(position - 1, m.Groups[2].Value.Trim('*')))
            { parsed.Clear(); break; }
        }
        if (parsed.Count > 0) return parsed;
        // Accept an ordinary paragraph too; don't fail on harmless formatting.
        var sentences = System.Text.RegularExpressions.Regex.Split(string.Join(" ", lines), @"[.!?]+")
            .Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
        if (sentences.Length == pending.Length)
            for (int i = 0; i < pending.Length; i++) parsed[pending[i]] = sentences[i];
        return parsed;
    }

    public static async Task<GenerationResult> GenerateAsync(string endings, string date, int temperature,
        AiSettings settings, Action<string>? progress = null, CancellationToken cancellationToken = default, HttpClient? client = null)
    {
        if (endings.Length == 0 || endings.Length > 100)
            throw new ArgumentException("Генератор поддерживает от 1 до 100 предложений. Сократите сообщение.");
        cancellationToken.ThrowIfCancellationRequested();
        StegoDecoder.ParseDate(date);
        StegoDecoder.ParseTemp(temperature.ToString());
        if (endings.Any(c => !StoryBank.Supports(c))) throw new ArgumentException("Недопустимые окончания.");
        string[] draft = StoryBank.Create(endings);
        GenerationResult Finish(string[] sentences, int aiCount, string? note)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < sentences.Length; i++)
                if (CheckSentence(sentences[i], endings[i], out var error) is null)
                    throw new InvalidOperationException($"Предложение {i + 1}: {error}");
            string story = string.Join(" ", sentences.Select(s => s.TrimEnd('.', '!', '?') + "."));
            if (sentences.Length != endings.Length || StegoDecoder.ExtractText(story).Letters != endings)
                throw new InvalidOperationException("Итоговый текст не прошёл проверку.");
            return new GenerationResult(story, aiCount, endings.Length, note);
        }
        GenerationResult Offline(string note) => Finish(draft, 0, note);
        if (settings.Provider == AiProvider.Local) return Offline("Локальный рассказ, без обращения к AI.");
        string provider = settings.Provider.ToString();
        try
        {
            settings = AiSettings.Resolve(settings);
            if (string.IsNullOrWhiteSpace(settings.ApiKey)) return Offline($"Нет ключа {provider}. Использован локальный рассказ.");
            var accepted = new List<string>();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(TimeSpan.FromSeconds(100));
            const int blockSize = 12;
            const int maxAttempts = 2;
            for (int offset = 0; offset < endings.Length; offset += blockSize)
            {
                int size = Math.Min(blockSize, endings.Length - offset);
                int[] block = Enumerable.Range(offset, size).ToArray();
                string feedback = "";
                string context = accepted.Count == 0 ? "Начни рассказ о прогулке у реки." : string.Join(" ", accepted.Select(s => s + "."));
                var good = new Dictionary<int, string>();
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string targets = string.Join("\n", block.Select(i => $"{i + 1}: буква {endings[i]}; готовое слово «{StoryBank.LongestWord(draft[i])}» ({StoryBank.LongestWord(draft[i]).Length} букв); пример: {draft[i]}."));
                    string prompt = $$"""
                        Напиши один красивый, естественный и связный рассказ на русском языке от первого лица, а не случайные фразы.
                        Дата {{date}}, температура {{temperature}} °C. Дату в ответ не включай, её добавит программа.
                        Русский алфавит: {{StegoDecoder.Alphabet}}. Ничего вычислять, шифровать или расшифровывать не надо.
                        Программа уже вычислила нужные буквы. Пиши ровно {{size}} предложений, каждое отдельной нумерованной строкой с номерами {{offset + 1}}–{{offset + size}}.
                        Для каждого предложения дано готовое опорное слово и проверенный пример. Используй слово в точной форме или своё подходящее слово с тем же окончанием.
                        Оно должно быть самым длинным русским словом предложения (при равной длине учитывается первое). Ставь остальные слова короче, либо такой же длины после опорного слова.
                        {{targets}}
                        Пример — подсказка, а не обязательный текст. Объедини всё в один сюжет, добавь естественные детали, логические переходы и завершение, не меняя нужных окончаний. Обычно 10–20 слов, допустимо 7–40. Без заголовка, сокращений, цифр внутри предложений и искусственных слов.
                        Предыдущий контекст: {{context}}
                        {{(offset + size == endings.Length ? "Заверши рассказ естественно." : "Продолжи историю, не заканчивая её.")}}
                        {{feedback}}
                        Ответ: только строки «номер: предложение».
                        """;
                    progress?.Invoke($"{provider}: предложения {offset + 1}–{offset + size} из {endings.Length}, попытка {attempt}/{maxAttempts}…");
                    using var request = BuildRequest(settings, prompt, size);
                    using var response = await (client ?? Client).SendAsync(request, budget.Token);
                    if (!response.IsSuccessStatusCode) return Offline($"{provider}: HTTP {(int)response.StatusCode}. Использован проверенный локальный рассказ.");
                    string body = await response.Content.ReadAsStringAsync(budget.Token);
                    Dictionary<int, string> proposed;
                    try { using var envelope = JsonDocument.Parse(body); proposed = ReadLines(ReadResponse(envelope.RootElement, settings.Provider), block); }
                    catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
                    { proposed = new Dictionary<int, string>(); }
                    var errors = new List<string>();
                    foreach (int i in block)
                    {
                        if (!proposed.TryGetValue(i, out string? text)) { errors.Add($"{i + 1}: нет строки"); continue; }
                        string? sentence = CheckSentence(text, endings[i], out string reason);
                        if (sentence == null) { errors.Add($"{i + 1}: {reason}. Готовый вариант: {draft[i]}."); continue; }
                        good[i] = sentence;
                    }
                    if (good.Count == size) break;
                    feedback = "Исправь только ошибки, остальные строки оставь неизменными. Верни все строки.\n" + string.Join("\n", errors) + "\nУже проверены:\n" + string.Join("\n", good.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key + 1}: {kv.Value}"));
                }
                if (good.Count != size) return Offline($"{provider} не выполнил условия. Использован проверенный локальный рассказ.");
                accepted.AddRange(block.Select(i => good[i]));
            }
            return Finish(accepted.ToArray(), endings.Length, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return Offline($"{provider}: время ответа истекло. Использован проверенный локальный рассказ."); }
        catch (Exception ex) when (ex is HttpRequestException or ArgumentException or InvalidOperationException)
        { return Offline($"{provider} недоступен или не настроен. Использован проверенный локальный рассказ."); }
    }

    internal static HttpRequestMessage BuildRequest(AiSettings settings, string prompt, int count)
    {
        if (settings.Provider == AiProvider.Gemini)
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(settings.Model)}:generateContent");
            request.Headers.Add("x-goog-api-key", settings.ApiKey);
            request.Content = JsonContent.Create(new {
                contents = new[] { new { role = "user", parts = new[] { new { text = prompt } } } },
                generationConfig = new { temperature = 0.7, maxOutputTokens = 8192 }
            });
            return request;
        }
        var payload = new Dictionary<string, object> {
            ["model"] = settings.Model,
            ["messages"] = new[] { new { role = "user", content = prompt } },
            ["temperature"] = 0.7,
            ["max_completion_tokens"] = 8192
        };
        if (settings.Model.StartsWith("openai/gpt-oss-", StringComparison.OrdinalIgnoreCase))
            payload["reasoning_effort"] = "low";
        var groq = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions");
        groq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        groq.Content = JsonContent.Create(payload);
        return groq;
    }

    internal static string ReadResponse(JsonElement root, AiProvider provider)
    {
        if (provider == AiProvider.Groq)
            return root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0) return "";
        var candidate = candidates[0];
        if (candidate.TryGetProperty("finishReason", out var reason) && reason.GetString() != "STOP") return "";
        if (!candidate.TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts)) return "";
        return string.Concat(parts.EnumerateArray()
            .Where(p => !(p.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True))
            .Select(p => p.TryGetProperty("text", out var text) ? text.GetString() : ""));
    }
}
