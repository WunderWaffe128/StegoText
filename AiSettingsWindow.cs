using System.Windows;
using System.Windows.Controls;

namespace StegoText;

public sealed class AiSettingsWindow : Window
{
    public AiSettings Settings { get; private set; }

    public AiSettingsWindow(AiSettings initial)
    {
        Settings = initial;
        Title = "Настройки AI";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = panel;
        void Label(string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0,12,0,6), TextWrapping = TextWrapping.Wrap });
        Label("Сервис (Local — проверенный текст без интернета)");
        var provider = new ComboBox { ItemsSource = Enum.GetValues<AiProvider>(), SelectedItem = initial.Provider, Padding = new Thickness(8) };
        panel.Children.Add(provider);
        Label("API-ключ");
        var key = new PasswordBox { Password = initial.ApiKey, Padding = new Thickness(10), FontSize = 16 };
        panel.Children.Add(key);
        Label("Модель");
        var model = new TextBox { Text = initial.Model };
        panel.Children.Add(model);
        Label("Ключ хранится только до закрытия программы. Если поле пустое, используются GEMINI_API_KEY / GROQ_API_KEY или User Secrets. При отсутствии ключа или отказе API будет показан проверенный локальный текст, с явной пометкой.");
        Label("Бесплатность зависит от модели и тарифа вашего проекта. Проверьте Free tier и квоты в Google AI Studio. Программа не меняет тариф и не включает оплату.");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Firebrick, Margin = new Thickness(0,10,0,0) };
        panel.Children.Add(error);
        var apply = new Button { Content = "Применить", IsDefault = true, Margin = new Thickness(0,16,0,0), Padding = new Thickness(12) };
        panel.Children.Add(apply);
        void Toggle() { bool online = (AiProvider)provider.SelectedItem != AiProvider.Local; key.IsEnabled = model.IsEnabled = online; }
        provider.SelectionChanged += (_, _) => { key.Clear(); model.Text = AiSettings.DefaultModel((AiProvider)provider.SelectedItem); Toggle(); };
        Toggle();
        apply.Click += (_, _) =>
        {
            try
            {
                var settings = new AiSettings((AiProvider)provider.SelectedItem, key.Password.Trim(), model.Text.Trim());
                settings.Validate();
                Settings = settings;
                DialogResult = true;
            }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        };
    }
}
