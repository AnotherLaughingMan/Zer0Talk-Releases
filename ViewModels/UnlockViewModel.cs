/*
    Unlock VM: validates passphrase against account; loads settings and contacts on success.
    - Supports lost passphrase recovery by rotating credentials.
*/
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;

using Zer0Talk.Services;

namespace Zer0Talk.ViewModels
{
    public class UnlockViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler? CloseRequested;

        private string _passphrase = string.Empty;
        private string _errorMessage = string.Empty;
    private bool _isRecovery;
        private string _recoveryUsername = string.Empty;
        private string _newPassphrase = string.Empty;
        private string _newPassphraseBackupStatus = string.Empty;
    private bool _hasNewPassphrase;
    private bool _rememberPassphrase;

        public string Passphrase { get => _passphrase; set { _passphrase = value; OnPropertyChanged(); (UnlockCommand as RelayCommand)?.RaiseCanExecuteChanged(); } }
        public string ErrorMessage { get => _errorMessage; set { _errorMessage = value; OnPropertyChanged(); } }
        public bool IsRecovery { get => _isRecovery; set { _isRecovery = value; OnPropertyChanged(); } }
        public string RecoveryUsername { get => _recoveryUsername; set { _recoveryUsername = value; OnPropertyChanged(); } }
        public string NewPassphrase { get => _newPassphrase; set { _newPassphrase = value; OnPropertyChanged(); } }
        public string NewPassphraseBackupStatus { get => _newPassphraseBackupStatus; private set { _newPassphraseBackupStatus = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasNewPassphraseBackupStatus)); } }
        public bool HasNewPassphraseBackupStatus => !string.IsNullOrWhiteSpace(NewPassphraseBackupStatus);
        public bool HasNewPassphrase { get => _hasNewPassphrase; set { _hasNewPassphrase = value; OnPropertyChanged(); } }
        public bool RememberPassphrase { get => _rememberPassphrase; set { _rememberPassphrase = value; OnPropertyChanged(); } }

        public ICommand UnlockCommand { get; }
    public ICommand LostPassphraseCommand { get; }
        public ICommand CancelRecoveryCommand { get; }
        public ICommand ConfirmRecoveryCommand { get; }
        public ICommand AcceptNewPassphraseCommand { get; }

        // Localized strings
        public string LocalizedTitle => Services.AppServices.Localization.GetString("Unlock.Title", "Zer0Talk Sign In");
        public string CurrentProfileName => Zer0Talk.Utilities.UserProfileManager.CurrentProfileName;
        public string LocalizedEnterPassphrase => Services.AppServices.Localization.GetString("Unlock.EnterPassphrase", "Enter passphrase to unlock");
        public string LocalizedPassphrase => Services.AppServices.Localization.GetString("Unlock.Passphrase", "Passphrase");
        public string LocalizedRememberPassphrase => Services.AppServices.Localization.GetString("Unlock.RememberPassphrase", "Remember passphrase");
        public string LocalizedRememberTooltip => Services.AppServices.Localization.GetString("Unlock.RememberTooltip", "Stores your passphrase securely. Do not enable this on shared devices.");
        public string LocalizedCloseApp => Services.AppServices.Localization.GetString("Unlock.CloseApp", "Close App");
        public string LocalizedLostPassphrase => Services.AppServices.Localization.GetString("Unlock.LostPassphrase", "Lost Passphrase?");
        public string LocalizedSignIn => Services.AppServices.Localization.GetString("Unlock.SignIn", "Sign In");
        public string LocalizedNewPassphraseWarning => Services.AppServices.Localization.GetString("Unlock.NewPassphraseWarning", "Write down this new passphrase now. You will not be able to recover it later.");
        public string LocalizedPassphraseBackupWarning => Services.AppServices.Localization.GetString("Unlock.PassphraseBackupWarning", "The profile-named plaintext backup in Documents is temporary. Move it to offline cold storage, or write down the passphrase and store it securely. If no backup path is shown, copy or write down the passphrase before continuing.");
        public string LocalizedISavedIt => Services.AppServices.Localization.GetString("Unlock.ISavedIt", "I saved it");
        public string LocalizedLostPassphraseRecovery => Services.AppServices.Localization.GetString("LostPassphrase.Title", "Lost Passphrase Recovery");
        public string LocalizedRecoveryWarning => Services.AppServices.Localization.GetString("LostPassphrase.Warning", "This will generate a NEW passphrase and re-encrypt your data. Continue?");
        public string LocalizedUsername => Services.AppServices.Localization.GetString("LostPassphrase.Username", "Username");
        public string LocalizedCancel => Services.AppServices.Localization.GetString("Common.Cancel", "Cancel");
        public string LocalizedGenerateNewPassphrase => Services.AppServices.Localization.GetString("LostPassphrase.GenerateNew", "Generate New Passphrase");

        public UnlockViewModel()
        {
            UnlockCommand = new RelayCommand(async _ => await UnlockAsync(), _ => CanUnlock());
            LostPassphraseCommand = new RelayCommand(_ => { /* now handled in code-behind launching dialog */ });
            CancelRecoveryCommand = new RelayCommand(_ => { IsRecovery = false; ErrorMessage = string.Empty; RecoveryUsername = ""; });
            ConfirmRecoveryCommand = new RelayCommand(async _ => await RecoverAsync());
            AcceptNewPassphraseCommand = new RelayCommand(_ => { if (HasNewPassphrase) CloseRequested?.Invoke(this, EventArgs.Empty); });
            try
            {
                // Prefer preference sidecar at startup so we can reflect checkbox state pre-unlock
                RememberPassphrase = AppServices.Settings.GetRememberPreference();
            }
            catch { }

            // Subscribe to language changes
            try
            {
                Action languageChangedHandler = () => { Avalonia.Threading.Dispatcher.UIThread.Post(RefreshLocalizedStrings); };
                AppServices.Localization.LanguageChanged += languageChangedHandler;
            }
            catch { }
        }

        private void RefreshLocalizedStrings()
        {
            OnPropertyChanged(nameof(LocalizedTitle));
            OnPropertyChanged(nameof(LocalizedEnterPassphrase));
            OnPropertyChanged(nameof(LocalizedPassphrase));
            OnPropertyChanged(nameof(LocalizedRememberPassphrase));
            OnPropertyChanged(nameof(LocalizedRememberTooltip));
            OnPropertyChanged(nameof(LocalizedCloseApp));
            OnPropertyChanged(nameof(LocalizedLostPassphrase));
            OnPropertyChanged(nameof(LocalizedSignIn));
            OnPropertyChanged(nameof(LocalizedNewPassphraseWarning));
            OnPropertyChanged(nameof(LocalizedISavedIt));
            OnPropertyChanged(nameof(LocalizedLostPassphraseRecovery));
            OnPropertyChanged(nameof(LocalizedRecoveryWarning));
            OnPropertyChanged(nameof(LocalizedUsername));
            OnPropertyChanged(nameof(LocalizedCancel));
            OnPropertyChanged(nameof(LocalizedGenerateNewPassphrase));
        }

        private bool CanUnlock() => !string.IsNullOrWhiteSpace(Passphrase);

        private async Task UnlockAsync()
        {
            try
            {
                // Normalize and validate passphrase against the account container
                var input = (Passphrase ?? string.Empty).Trim();
                var account = AppServices.Accounts.LoadAccount(input);
                AppServices.Passphrase = input;
                SaveProfilePassphraseBackup(input);
                // Load identity keys into memory
                AppServices.Identity.LoadFromAccount(account);

                // Load settings; if decrypt fails, recover with defaults and notify user.
                try
                {
                    AppServices.Settings.Load(AppServices.Passphrase);
                }
                catch (Exception settingsEx)
                {
                    AppServices.Settings.ResetToDefaults(AppServices.Passphrase);
                    try
                    {
                        AppServices.Notifications.PostNotice(
                            Zer0Talk.Models.NotificationType.Warning,
                            "Settings could not be decrypted and were reset to secure defaults.",
                            isPersistent: true);
                    }
                    catch { }
                    try { Zer0Talk.Utilities.Logger.Warning($"Settings auto-reset during unlock: {settingsEx.Message}", source: nameof(UnlockViewModel), categoryOverride: "settings"); } catch { }
                }

                // Load contacts (non-fatal if it fails; service logs internally)
                AppServices.Contacts.Load(AppServices.Passphrase);

                // Ensure display name persists in account and is reflected into settings if settings has none
                try
                {
                    if (string.IsNullOrWhiteSpace(AppServices.Settings.Settings.DisplayName) && !string.IsNullOrWhiteSpace(account.DisplayName))
                    {
                        AppServices.Settings.Settings.DisplayName = account.DisplayName;
                        AppServices.Settings.Save(AppServices.Passphrase);
                    }
                }
                catch { }

                // Persist remembered passphrase if requested (or preference was kept but secret purged)
                if (RememberPassphrase)
                {
                    // Always persist current passphrase and preference
                    AppServices.Settings.SetRememberedPassphrase(input);
                    AppServices.Settings.Settings.RememberPassphrase = true;
                    AppServices.Settings.Save(AppServices.Passphrase);
                }

                // Apply theme immediately so Unlock reflects Light/Sandy/Butter before closing
                AppServices.Theme.SetTheme(AppServices.Settings.Settings.Theme);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Render);

                // Signal lock service via Passphrase being non-empty; then request window close
                CloseRequested?.Invoke(this, EventArgs.Empty);
            }
            catch
            {
                ErrorMessage = "Invalid passphrase.";
                try { AppServices.Passphrase = string.Empty; } catch { }
            }
            return;
        }

        private async Task RecoverAsync()
        {
            // Warning + confirmation via dialog
            var ok = await AppServices.Dialogs.ConfirmWarningAsync(
                "Lost Passphrase Recovery",
                "This will generate a NEW passphrase and re-encrypt your data. Continue?",
                "Proceed",
                "Cancel");
            if (!ok) return;

            try
            {
                var newPass = await AppServices.Accounts.RecoverLostPassphraseAsync(() => Task.FromResult(true));
                var backupResult = SaveProfilePassphraseBackup(newPass);
                NewPassphraseBackupStatus = backupResult.Succeeded
                    ? $"Temporary backup file: {backupResult.Path}"
                    : $"Backup file was not saved: {backupResult.Error}. Write down the passphrase and store it securely.";
                NewPassphrase = newPass;
                HasNewPassphrase = true;
                IsRecovery = false;
                ErrorMessage = string.Empty;
            }

            catch (Exception ex)
            {
                ErrorMessage = ex.Message;
            }
        }

        private static ProfilePassphraseBackupResult SaveProfilePassphraseBackup(string passphrase)
        {
            try
            {
                Zer0Talk.Utilities.UserProfileManager.SetLastUsedProfile(Zer0Talk.Utilities.AppDataPaths.ProfileSuffix);
                var result = ProfilePassphraseBackupService.SaveForCurrentProfile(passphrase);
                if (!result.Succeeded)
                {
                    Zer0Talk.Utilities.Logger.Warning($"Profile passphrase backup could not be updated: {result.Error}", source: nameof(ProfilePassphraseBackupService), categoryOverride: "profile");
                    AppServices.Notifications.PostNotice(
                        Zer0Talk.Models.NotificationType.Warning,
                        "Profile passphrase backup could not be updated.",
                        isPersistent: true,
                        playAudio: false);
                }
                return result;
            }
            catch (Exception ex)
            {
                Zer0Talk.Utilities.Logger.Warning($"Profile passphrase backup update failed: {ex.Message}", source: nameof(ProfilePassphraseBackupService), categoryOverride: "profile");
                return new ProfilePassphraseBackupResult(false, string.Empty, ex.Message);
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
