using System.Globalization;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace StegoText;

public partial class MainWindow : Window
{
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(93, 105, 118));
    private static readonly Brush Error = new SolidColorBrush(Color.FromRgb(180, 35, 24));
    private static readonly Brush Success = new SolidColorBrush(Color.FromRgb(23, 107, 98));

    private AiSettings aiSettings = new(AiProvider.Gemini, "", AiSettings.DefaultModel(AiProvider.Gemini));
    private CancellationTokenSource? generationCancellation;

    public MainWindow()
    {
        InitializeComponent();
        DateInput.Text = DateTime.Today.ToString("dd.MM", CultureInfo.InvariantCulture);
        UpdateAiHint();
        Closed += (_, _) => generationCancellation?.Cancel();
    }

    private void AiChanged(object sender, RoutedEventArgs e) => UpdateAiHint();

    private void UpdateAiHint()
    {
        if (AiHint is null || AiEnabled is null) return;
        AiHint.Text = AiEnabled.IsChecked == true
            ? $"Включён: генерация текста ({aiSettings.Provider})"
            : "Выключен: только буквы";
    }

    private void SetStatus(string message, Brush? color = null)
    {
        StatusText.Text = message;
        StatusText.Foreground = color ?? Muted;
    }

    private void ClearResult()
    {
        OutputText.Clear();
        OutputHint.Text = "Здесь появится результат операции";
        CopyButton.IsEnabled = TransferButton.IsEnabled = false;
    }

    private void ShowResult(string result, string hint, string status)
    {
        OutputText.Text = result;
        OutputHint.Text = hint;
        CopyButton.IsEnabled = TransferButton.IsEnabled = true;
        SetStatus(status, Success);
    }

    private void SetBusy(bool busy)
    {
        EncodeButton.IsEnabled = DecodeButton.IsEnabled = !busy;
        DateInput.IsEnabled = TemperatureInput.IsEnabled = AiEnabled.IsEnabled = !busy;
        InputText.IsReadOnly = busy;
        LoadButton.IsEnabled = !busy;
        CopyButton.IsEnabled = TransferButton.IsEnabled = !busy && OutputText.Text.Length > 0;
        SettingsButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
        EncodeButton.Content = busy ? "Составление текста…" : "Зашифровать";
    }

    private static string PrepareMessage(string input)
    {
        // Supported message: Russian letters, digits, spaces and punctuation.
        // Normalize line breaks and repeated whitespace, but never silently remove punctuation.
        string message = Regex.Replace(input.Trim(), @"\s+", " ").ToUpperInvariant();
        if (message.Length == 0) throw new ArgumentException("Введите сообщение в левом окне.");
        if (message.Any(c => StegoDecoder.Supported.IndexOf(c) < 0))
            throw new ArgumentException("Используйте русские буквы, цифры 0–9, пробелы и знаки: . , \" ? ! ; : ( ) -");
        return message;
    }

    private async void Encode_Click(object sender, RoutedEventArgs e)
    {
        ClearResult();
        try
        {
            string message = PrepareMessage(InputText.Text);
            string date = DateInput.Text.Trim();
            var (day, month) = StegoDecoder.ParseDate(date);
            int temp = StegoDecoder.ParseTemp(TemperatureInput.Text);
            int shift = day + month + temp;
            string endings = StegoDecoder.EncodeEndings(message, shift);
            if (StegoDecoder.DecodeEndings(endings, shift).Text != message)
                throw new InvalidOperationException("Не удалось проверить результат шифрования.");
            if (AiEnabled.IsChecked != true)
            {
                ShowResult(string.Join(" ", endings.ToCharArray()), "Зашифрованные буквы", $"Готово. Сдвиг: {shift:+0;-0;0}. Букв: {endings.Length}. Для обратного преобразования используйте ту же дату и температуру.");
                return;
            }
            SetBusy(true);
            SetStatus("Составление рассказа и проверка окончаний каждого предложения…");
            generationCancellation = new CancellationTokenSource();
            var generation = await AiGenerator.GenerateAsync(endings, date, temp, aiSettings, progress => SetStatus(progress), generationCancellation.Token);
            string container = generation.Text;
            var extracted = StegoDecoder.ExtractText(container);
            var decoded = StegoDecoder.DecodeEndings(extracted.Letters, shift, extracted.Words);
            if (decoded.Text != message || extracted.Letters != endings)
                throw new InvalidOperationException("Текст не прошёл проверку. Повторите генерацию.");
            string withHeader = StegoDecoder.FormatHeader(date, temp) + "\n\n" + container;
            var header = StegoDecoder.ReadHeader(withHeader);
            if (header is null || header.Value.Body != container)
                throw new InvalidOperationException("Не удалось проверить заголовок контейнера.");
            ShowResult(withHeader, "Готовый текст со скрытым сообщением", $"Проверено: {extracted.Words.Count + 1} предложений с датой; из них {extracted.Words.Count} несут данные; AI: {generation.AiCount} из {generation.Total}.");
            if (generation.AiCount < generation.Total)
            {
                OutputHint.Text = "Проверенный локальный рассказ — без AI";
                SetStatus($"{generation.Note} Сообщение восстановлено точно. Предложений с датой: {extracted.Words.Count + 1}.", Muted);
            }
        }
        catch (OperationCanceledException) { SetStatus("Генерация отменена. Результат не создан."); }
        catch (Exception ex) { SetStatus(ex.Message, Error); }
        finally { generationCancellation?.Dispose(); generationCancellation = null; SetBusy(false); }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => generationCancellation?.Cancel();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AiSettingsWindow(aiSettings) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            aiSettings = dialog.Settings;
            UpdateAiHint();
            SetStatus("Настройки применены. Ключ из окна хранится только до закрытия программы.");
        }
    }

    private void Decode_Click(object sender, RoutedEventArgs e)
    {
        ClearResult();
        try
        {
            string input = InputText.Text.Trim();
            if (input.Length == 0) throw new ArgumentException("Вставьте текст или зашифрованные буквы в левое окно.");
            // Prefer the parameters embedded in the header, if present.
            var header = StegoDecoder.ReadHeader(input);
            if (header is { } metadata)
            {
                DateInput.Text = metadata.Date;
                TemperatureInput.Text = metadata.Temperature.ToString(CultureInfo.InvariantCulture);
                input = metadata.Body;
                if (input.Length == 0) throw new ArgumentException("После даты и температуры отсутствует рассказ.");
            }
            var (day, month) = StegoDecoder.ParseDate(DateInput.Text);
            int key = day + month + StegoDecoder.ParseTemp(TemperatureInput.Text);
            // Single-letter tokens or one unbroken sequence are the raw-letter format.
            if (header is null && Regex.IsMatch(input, @"^(?:[А-Яа-яЁё]+|[А-Яа-яЁё](?:\s+[А-Яа-яЁё])*)$"))
            {
                var result = StegoDecoder.DecodeEndings(input, key);
                ShowResult(result.Text, "Расшифрованное сообщение", $"Готово. Сдвиг: {key:+0;-0;0}. Использованы дата и температура из полей.");
                return;
            }
            var extracted = StegoDecoder.ExtractText(input);
            var decoded = StegoDecoder.DecodeEndings(extracted.Letters, key, extracted.Words);
            ShowResult(decoded.Text, "Извлечённое сообщение", $"Готово. Сдвиг: {key:+0;-0;0}. Предложений: {extracted.Words.Count}. {(header is not null ? "Дата и температура считаны из текста." : "Использованы параметры из полей.")} AI не требуется.");
        }
        catch (Exception ex) { SetStatus(ex.Message, Error); }
    }

    private void Load_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Открыть текст",
            Filter = "Текст и документы Word (*.txt;*.docx)|*.txt;*.docx|Текстовые файлы (*.txt)|*.txt|Документы Word (*.docx)|*.docx",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            string text = TextFileLoader.Read(dialog.FileName);
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("В файле нет текста.");
            InputText.Text = text;
            ClearResult();
            SetStatus($"Загружен файл: {System.IO.Path.GetFileName(dialog.FileName)}", Success);
            InputText.Focus();
        }
        catch (Exception ex) { SetStatus($"Не удалось открыть файл: {ex.Message}", Error); }
    }

    private void Transfer_Click(object sender, RoutedEventArgs e)
    {
        if (OutputText.Text.Length == 0) return;
        InputText.Text = OutputText.Text;
        ClearResult();
        InputText.Focus();
        SetStatus("Результат перенесён в левое окно. Выберите действие.");
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (OutputText.Text.Length == 0) return;
        try { Clipboard.SetText(OutputText.Text); SetStatus("Результат скопирован.", Success); }
        catch (Exception ex) { SetStatus(ex.Message, Error); }
    }
}
