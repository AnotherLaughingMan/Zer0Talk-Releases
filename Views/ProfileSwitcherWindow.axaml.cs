using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using Zer0Talk.Services;
using Zer0Talk.Utilities;

namespace Zer0Talk.Views;

public partial class ProfileSwitcherWindow : Window
{
    public WindowBase? RestartOwner { get; set; }

    private ComboBox? _profilesCombo;
    private TextBox? _newProfileNameBox;
    private TextBlock? _profilePathText;
    private TextBlock? _errorText;

    public ProfileSwitcherWindow()
    {
        InitializeComponent();
        _profilesCombo = this.FindControl<ComboBox>("ProfilesCombo");
        _newProfileNameBox = this.FindControl<TextBox>("NewProfileNameBox");
        _profilePathText = this.FindControl<TextBlock>("ProfilePathText");
        _errorText = this.FindControl<TextBlock>("ErrorText");
        RefreshProfiles(AppDataPaths.ProfileSuffix);
        if (_profilesCombo is not null) _profilesCombo.SelectionChanged += (_, _) => UpdateSelectedPath();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void DragBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;
        if (e.Source is Avalonia.Visual visual && (visual is Button || visual.FindAncestorOfType<Button>() is not null)) return;
        if (WindowDragHelper.TryBeginMoveDrag(this, e)) e.Handled = true;
    }

    private void RefreshProfiles(string? selectSuffix)
    {
        if (_profilesCombo is null) return;
        var profiles = UserProfileManager.DiscoverProfiles();
        _profilesCombo.ItemsSource = profiles;
        foreach (var profile in profiles)
        {
            if (string.Equals(profile.Suffix, selectSuffix, StringComparison.OrdinalIgnoreCase))
            {
                _profilesCombo.SelectedItem = profile;
                break;
            }
        }

        UpdateSelectedPath();
    }

    private void UpdateSelectedPath()
    {
        if (_profilePathText is null) return;
        _profilePathText.Text = _profilesCombo?.SelectedItem is UserProfileOption profile
            ? profile.DataDirectory
            : string.Empty;
    }

    private void CreateProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_newProfileNameBox is null) return;
        if (!UserProfileManager.TryCreateProfile(_newProfileNameBox.Text, out var created, out var error))
        {
            if (_errorText is not null) _errorText.Text = error;
            return;
        }

        if (_errorText is not null) _errorText.Text = string.Empty;
        _newProfileNameBox.Text = string.Empty;
        RefreshProfiles(created!.Suffix);
    }

    private async void SwitchProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_profilesCombo?.SelectedItem is not UserProfileOption selected) return;
        if (string.Equals(selected.Suffix, AppDataPaths.ProfileSuffix, StringComparison.OrdinalIgnoreCase))
        {
            Close();
            return;
        }

        var selectedSuffix = selected.Suffix;
        var selectedName = selected.Name;
        Close();

        var confirmed = await AppServices.Dialogs.ConfirmWarningAsync(
            "Switch profile",
            $"Zer0Talk will restart using the '{selectedName}' profile. Data in the current profile will remain separate.",
            "Switch and restart",
            "Cancel");
        if (!confirmed) return;

        if (!ProfileRestartService.TryRestartToProfile(selectedSuffix, RestartOwner ?? Owner, out var error))
        {
            await AppServices.Dialogs.ConfirmAlertAsync(
                "Profile switch failed",
                $"Could not restart with that profile: {error}");
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
