using System.Windows;

namespace PDFWorkbench.Presentation.Views;

/// <summary>Small reusable one-field input dialog used by the Tools pane.</summary>
public partial class InputDialog : Window
{
    private readonly bool _isPassword;

    public string Value => _isPassword ? PasswordBox.Password : ValueBox.Text;

    public InputDialog(string title, string prompt, string initialValue = "", bool isPassword = false)
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = prompt;
        _isPassword = isPassword;
        if (isPassword)
        {
            ValueBox.Visibility = Visibility.Collapsed;
            PasswordBox.Visibility = Visibility.Visible;
            PasswordBox.Password = initialValue;
            Loaded += (_, _) => PasswordBox.Focus();
        }
        else
        {
            ValueBox.Text = initialValue;
            Loaded += (_, _) => { ValueBox.Focus(); ValueBox.SelectAll(); };
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    /// <summary>Shows the dialog; returns null when cancelled.</summary>
    public static string? Show(Window? owner, string title, string prompt,
        string initialValue = "", bool isPassword = false)
    {
        var dialog = new InputDialog(title, prompt, initialValue, isPassword) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }
}
