using System.Windows;

namespace ProjectAtlas.App.Views;

public partial class TextPromptDialog : Window
{
    public TextPromptDialog(
        string title,
        string message,
        string initialValue,
        bool isSecret = false)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        if (isSecret)
        {
            ValueTextBox.Visibility = Visibility.Collapsed;
            SecretBox.Visibility = Visibility.Visible;
            SecretBox.Password = initialValue;
        }
        else
        {
            ValueTextBox.Text = initialValue;
        }
        Loaded += (_, _) =>
        {
            if (isSecret)
            {
                SecretBox.Focus();
                SecretBox.SelectAll();
            }
            else
            {
                ValueTextBox.Focus();
                ValueTextBox.SelectAll();
            }
        };
    }

    public string Value => SecretBox.Visibility == Visibility.Visible
        ? SecretBox.Password
        : ValueTextBox.Text;

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        if (SecretBox.Visibility != Visibility.Visible && string.IsNullOrWhiteSpace(Value))
        {
            MessageBox.Show(
                "内容不能为空。",
                "Project Atlas",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
