using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CraftDeck.Dialogs;
using CraftDeck.Models;
using CraftDeck.Services;

namespace CraftDeck.Views;

public record AccountCard(Account A)
{
    public Account Account => A;
    public string Id => A.Id;
    public string Name => A.Username;
    public string TypeBadge => A.IsMicrosoft ? "Microsoft" : A.IsElyBy ? "ely.by" : "offline";
    public bool IsActive { get; init; }
    public Visibility ActiveBadge => IsActive ? Visibility.Visible : Visibility.Collapsed;
}

public partial class AccountsView : UserControl
{
    public AccountsView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        var active = AccountService.Active()?.Id;
        AccountsList.ItemsSource = AccountService.All()
            .Select(a => new AccountCard(a) { IsActive = a.Id == active }).ToList();
    }

    private void Hint(string text)
    {
        AddHint.Text = text;
        AddHint.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        Hint("");
        OfflineRow.Visibility = Visibility.Collapsed;
        AddPopup.IsOpen = true;
    }

    private void Popup_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_signIn != null) CancelSignIn();
        else AddPopup.IsOpen = false;
        e.Handled = true;
    }

    private void OfflineTile_Click(object sender, RoutedEventArgs e)
    {
        OfflineRow.Visibility = Visibility.Visible;
        OfflineBox.Focus();
    }

    private void Offline_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AddOffline_Click(sender, e);
    }

    private void AddOffline_Click(object sender, RoutedEventArgs e)
    {
        var name = OfflineBox.Text.Trim();
        if (name.Length == 0)
        {
            Hint("Type a nickname first.");
            OfflineBox.Focus();
            return;
        }
        var a = AccountService.AddOffline(name);
        if (AccountService.All().Count == 1) AccountService.SetActive(a.Id);
        OfflineBox.Text = "";
        AddPopup.IsOpen = false;
        Refresh();
    }

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject d) return;
        for (DependencyObject? o = d; o != null; o = VisualTreeHelper.GetParent(o))
            if (o is System.Windows.Controls.Primitives.ButtonBase) return;
        var id = FindId(d);
        if (id == null || id == AccountService.Active()?.Id) return;
        AccountService.SetActive(id);
        Refresh();
    }

    private static string? FindId(DependencyObject d)
    {
        while (d != null)
        {
            if (d is FrameworkElement fe && fe.DataContext is AccountCard card) return card.Id;
            d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) as DependencyObject;
        }
        return null;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var a = AccountService.All().FirstOrDefault(x => x.Id == id);
        if (a == null) return;
        if (ConfirmDialog.Ask(Window.GetWindow(this), "Remove account",
                $"Remove account “{a.Username}”?", "The instance files stay untouched.", "Remove"))
        {
            AccountService.Remove(id);
            Refresh();
        }
    }

    private string? _code;
    private CancellationTokenSource? _signIn;

    private async void AddMicrosoft_Click(object sender, RoutedEventArgs e) => await SignInAsync("Microsoft",
        (ui, onCode, ct) => MicrosoftAuth.LoginInBrowserAsync(ui, onCode, ct), AccountService.AddMicrosoft);

    private async void AddElyBy_Click(object sender, RoutedEventArgs e) => await SignInAsync("Ely.by",
        (ui, onCode, ct) => ElyByAuth.LoginInBrowserAsync(ui, onCode, ct), AccountService.AddElyBy);

    private async Task SignInAsync(string label,
        Func<IProgress<string>?, Action<string>?, CancellationToken, Task<AuthResult>> login,
        Func<AuthResult, Account> add)
    {
        if (_signIn != null) return;
        var main = MainWindow.Main!;
        using var cts = new CancellationTokenSource();
        _signIn = cts;
        _code = null;
        CodeText.Text = "";
        CopyCodeText.Text = "Copy code";
        CopyCodeBtn.Visibility = Visibility.Collapsed;
        OfflineRow.Visibility = Visibility.Collapsed;
        CancelSignInBtn.IsEnabled = true;
        CodeRow.Visibility = Visibility.Visible;
        AddPopup.StaysOpen = true;
        SetTilesEnabled(false);
        main.SetProgress(label + " browser sign-in…");
        Hint("Opening the browser — the sign-in code will show here.");
        try
        {
            var progress = new Progress<string>(t =>
            {
                if (cts.IsCancellationRequested) return;
                main.SetProgress(t);
                Hint(t);
            });
            Action<string> onCode = code =>
            {
                if (!cts.IsCancellationRequested) ShowCode(code);
            };
            var res = await login(progress, onCode, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            AccountService.SetActive(add(res).Id);
            Hint("");
            AddPopup.IsOpen = false;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Hint("Sign-in cancelled.");
        }
        catch (Exception) when (cts.IsCancellationRequested)
        {
            Hint("Sign-in cancelled.");
        }
        catch (Exception ex)
        {
            Hint(label + " login failed — " + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_signIn, cts))
            {
                _signIn = null;
                _code = null;
                CodeText.Text = "";
                CopyCodeText.Text = "Copy code";
                CopyCodeBtn.Visibility = Visibility.Collapsed;
                CodeRow.Visibility = Visibility.Collapsed;
                AddPopup.StaysOpen = false;
                SetTilesEnabled(true);
                main.SetIdle();
                Refresh();
            }
        }
    }

    private void SetTilesEnabled(bool enabled)
    {
        MsTile.IsEnabled = enabled;
        OfflineTile.IsEnabled = enabled;
        ElyTile.IsEnabled = enabled;
    }

    private void CancelSignIn_Click(object sender, RoutedEventArgs e) => CancelSignIn();

    private void CancelSignIn()
    {
        if (_signIn == null) return;
        CancelSignInBtn.IsEnabled = false;
        Hint("Cancelling sign-in…");
        _signIn.Cancel();
    }

    private void ShowCode(string code)
    {
        _code = code;
        CodeText.Text = code;
        CopyCodeBtn.Visibility = Visibility.Visible;
        CodeRow.Visibility = Visibility.Visible;
    }

    private void CopyCode_Click(object sender, RoutedEventArgs e)
    {
        if (_code == null) return;
        try
        {
            Clipboard.SetText(_code);
        }
        catch
        {
            Hint("Couldn't reach the clipboard — type the code " + _code + " yourself.");
            return;
        }
        CopyCodeText.Text = "Copied";
    }
}
