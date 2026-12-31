# Changelog

All notable changes to Zer0Talk are documented in this file.

## How to use this file

1. Add new work under `## [Unreleased]` as you build it.
2. Keep entries grouped only under these headings:
   - `### Added`
   - `### Updated`
   - `### Fixed`
3. On release day, copy `Unreleased` into a version section and clear `Unreleased`.

## Pre-Release Checklist

Run this checklist before creating a release tag.

- [ ] Confirm `## [Unreleased]` contains all shipped work under `Added`, `Updated`, and `Fixed`.
- [ ] Verify app and relay versions are aligned in `Directory.Build.props` and installer display version is updated.
- [ ] Run local build validation (`dotnet: build`) and resolve blocking errors.
- [ ] Build release artifacts (zip + installer) and confirm expected file names/version.
- [ ] Ensure release assets include updater prerequisites: installer, release archive, and `update-manifest.json`.
- [ ] Verify `update-manifest.json` values: `version`, `tag`, `installerUrl`, `sha256`, and release notes URL.
- [ ] Publish/tag release in `AnotherLaughingMan/Zer0Talk-Releases` and confirm assets are attached.
- [ ] Move `Unreleased` notes into the new version section and reset `Unreleased` placeholders.

## [Unreleased]

### Added
- _None yet._

### Updated
- _None yet._

### Fixed
- **Profile switch dialog layout and confirmation**: gave the chooser enough height to prevent its footer buttons overlapping the profile form, removed its always-on-top behavior, and close it before showing the restart confirmation.

## [0.0.4.12-Alpha] - 2026-12-31

### Added
- **User profile switching**: added profile selection on unlock and in Settings/account menus, with empty profile creation and restart-based switching; existing Default and named AppData folders are retained and discovered.
- **Profile-specific passphrase backups**: successful account creation, unlock, and passphrase recovery update a plaintext `passphrase-<profile>.txt` in that profile's Documents folder. Creation and recovery remind users that Documents is temporary and to move the file to offline cold storage or securely store a written copy; the legacy Documents backup migrates into Default's profile folder.
- **Contact backup management**: Settings > General now creates encrypted contact snapshots, verifies all retained backups and reports unreadable files, and restores the newest readable backup after preserving the current contacts in a safety snapshot.

### Updated
- **Version alignment to Alpha v.0.0.4.12**: client and relay now share version `0.0.4.12`; the installer display version is aligned.
- **Application icon refresh**: replaced the client app, taskbar, system tray, installer, and custom title-bar artwork with the new transparent icon; the relay server retains its separate branding.
- **Privacy defaults**: desktop message notifications now hide message previews by default, and logging requires explicit opt-in in all configurations.
- **Verified contact key pinning**: completed trust ceremonies now persist the observed public key as the expected key for future session checks.
- **Backup scope**: normal backups no longer include diagnostic logs.
- **Avatar backup coverage**: encrypted full backups now include the peer avatar cache, so restored backups retain cached contact avatars.
- **General Settings privacy organization**: grouped screen capture, notification previews, public-key visibility, streamer mode, and avatar sharing controls in one Privacy card.
- **Avatar cache maintenance**: added a non-destructive Refresh Avatar Cache action that reloads cached avatar bindings.

### Fixed
- **Security audit remediation: inbound abuse and unverified links**: capped pending requests, rejected message/profile/avatar traffic from unaccepted peers, gated link previews for unverified contacts, and revalidated preview destinations at each socket connection. Receivers can configure unverified-contact message/window thresholds, base mute hours (minimum 1), and additive hours per further attempt (0 disables extension); active mute deadlines persist in encrypted profile settings. Defaults remain 5 messages/minute, 10 excess attempts, 1-hour base mute, and +1 hour per further attempt. Unverified profile text is visibly flagged.
- **Installer payload validation**: single-file installer builds now require the configured app ZIP, give it a stable embedded resource name, and run a package-validation preflight before publishing.
- **Markdown and standalone emoji rendering**: Markdown remains in the message rendering path while emoji-only content keeps its large font, including messages split across multiple paragraphs.
- **Interrupted encrypted writes and contact recovery**: `.p2e` saves now replace files atomically, queued contact saves flush after shutdown stops their producers, contact loading restores the newest readable backup when the primary file is damaged, and failed loads cannot be overwritten with empty data.
- **Full backup restore safety**: restore now stages and validates the archive first, then creates an encrypted pre-restore profile snapshot before applying it; the UI reports where the safety copy is kept.
- **Contact test data isolation**: contact-service tests now write under isolated test profiles instead of the user's Default AppData folder.
- **Plaintext backup export/import**: removed the legacy ZIP path so standard backup exchange is encrypted-only.
- **Incoming message persistence and background notifications**: malformed wire metadata or a UI-side exception can no longer prevent message storage and notification processing; incoming messages now alert while the app is minimized or in the system tray, including when local presence is `Offline`.
- **Local contact recovery**: recovery now merges every retained encrypted contacts backup, newest first, instead of relying only on the newest snapshot when it is partial or empty.
- **Verification notices**: failed verification requests and completions received before peer identity binding now surface actionable security notices instead of opening a local ceremony or failing silently.

## [0.0.4.11-Alpha-Win10 Hotfix] - 2026-07-08

### Fixed
- **Windows 10 auto-update launch compatibility**: installer launch now passes quoted shell arguments through `ProcessStartInfo.Arguments`, avoiding Windows ShellExecute edge cases where silent update flags could be dropped.

### Notes
- **Hotfix for Windows 10 users**: use the `Win10-Hotfix` installer/artifacts if AutoUpdate launches the installer incorrectly or silently falls back to the installer UI.
- **Compact Mode preserved**: this hotfix includes the `0.0.4.11` Compact Mode implementation from `indev`.
- **Version number unchanged**: this hotfix remains on app version `0.0.4.11`; users already on `0.0.4.11` who do not receive an update prompt should install the hotfix installer manually.

## [0.0.4.11-Alpha] - 2026-06-30

### Added
- **Compact Mode (opt-in)**: added `CompactModeEnabled` with a contacts-focused primary layout that opens conversations in dedicated compact chat windows.
- **Compact conversation window surface**: introduced `CompactConversationWindow` with custom chrome, inline search, pinned preview strip, emoji picker, and per-window layout persistence.
- **Window geometry autosave helper**: added `WindowLayoutAutosave` for debounced, runtime `LayoutCache` persistence.
- **Keyboard behavior policy helpers**: introduced `ComposerEnterPolicy` and `OverlayEscapePolicy` to centralize Enter/Escape handling consistency.

### Updated
- **Main shell compact-mode behavior**: main window now supports compact-width mode, mode-aware notification/power button placement, and separate normal/compact layout cache keys.
- **Settings > General compact toggle**: replaced the previous font-family row with localized compact-mode controls and help text.
- **Build version target moved forward**: project version alignment now targets `0.0.4.11` for current builds (`Directory.Build.props`) and installer display version (`InstallMe.Lite/installer-config.json`).

## [0.0.4.10-Alpha] - 2026-06-05

### Added
- _None yet._

### Updated
- **Version alignment to Alpha v.0.0.4.10**: shared project version (`Directory.Build.props`), client/relay prototype badge format (`Alpha v.0.0.4.10`), and installer `displayVersion` now align to `0.0.4.10`.

### Fixed
- **DH ratchet removed from transport protocol**: removed ratchet negotiation and ratchet frame processing from identity/session handling and transport decryption paths to eliminate direct-session instability that caused message/avatar propagation failures.
- **Direct/Relay badge visibility regression**: connection mode lookup now normalizes `uid` and `usr-uid` forms consistently when reading live session mode, restoring contact-row Direct/Relay indicators when session keys use alternate UID prefixes.
- **Update prompt action state**: Alerts update cards no longer render disabled simulated Yes/No controls for real update notices; actionable update prompts now show active decision buttons when a pending update exists.
- **Duplicate update prompt suppression**: auto-update prompt notices are now deduplicated by update-origin/version and stale prompt origins are pruned, preventing back-to-back duplicate update cards.
- **Avatar download/cache race and burst edge case**: direct-session avatar frames received before identity binding are now buffered and applied after bind, and first-time avatar receipts bypass global burst throttling so initial peer avatars are not permanently skipped under connection spikes.
- **Contact online-state accuracy**: contacts stay dimmed/offline until a live encrypted session is established, preventing flash-online states during direct, relay, and federation connection attempts.

## [0.0.4.09-Alpha HOTFIX-1] - 2026-06-03

### Added
- **Contact context-menu resend action**: added `Resend Invite` to contact right-click actions for recovery when an invite path stalls.
- **Mutual-contact relationship flag**: added persisted `Contact.IsMutual` state and merge-safe handling so duplicate contact consolidation preserves relationship status.

### Updated
- **Invite acceptance now establishes mutual state consistently**: accepted contact requests now persist mutual relationship status in both inbound and outbound acceptance paths.
- **Duplicate-contact safety in contact workflows**: add/import/sanitize paths now merge duplicates instead of dropping data, preserving names, trust/verification flags, and relay preferences.

### Fixed
- **Resend-invite safety gating**: blocked contacts cannot be re-invited, and resend is disabled for already-mutual contacts.
- **One-way add regression**: add-contact flows now rely on request/accept handshake semantics instead of local-only insertion for unreachable peers.
- **Connection edge-case polish**: improved direct/relay indicator correctness, disconnect-driven presence demotion, and unverified-banner/profile refresh behavior to reduce stale UI states.
- **Chat error-banner placement**: connection/add-contact errors now surface in the chat banner area above the message canvas rather than under the contacts search field.
- **Avatar share/display consistency**: incoming peer avatars now follow normalized UID cache paths and trigger UI refresh reliably, preventing avatar mismatch/stale-display edge cases.

## [0.0.4.09-Alpha] - 2026-06-03

### Added
- **Optional session forward secrecy ratchet**: compatible peers now negotiate a DH ratchet after session setup and rotate transport keys in-band during a live conversation, reducing exposure if a long-lived session key is ever compromised while preserving backward compatibility with older clients.
- **Threat model document**: added `THREAT-MODEL.md` with explicit security assumptions, adversary model, non-goals, and plain-language statements about endpoint compromise, metadata exposure, timing analysis, and other limits that Zer0Talk does not claim to solve.
- **Reproducible build guide**: added `REPRODUCIBLE-BUILD.md` to document the pinned SDK, rebuild-and-verify workflow, and the current limits that prevent fully bit-for-bit reproducible release artifacts.
- **Connection telemetry and relay health surfacing**: added connection stats counters and relay health snapshots into monitoring paths.
- **Contact recovery and backup tooling**: added local-source contact recovery and rolling encrypted contact backups with configurable retention controls.
- **Update prompt decision flow**: added actionable update notices with install/postpone decision handling and postpone window support.
- **New built-in themes**: added `Monokai Dimmed`, `High Contrast`, `High Contrast Dark`, `High Visibility`, and `Mercer Blue` (inspired by `#778B8F`) as built-in selectable themes in Settings > Appearance.
- **Two-party verification ceremony coordination (35s window)**: verification now requires both participants to press **Verify** within a shared 35-second window; local verify enters a waiting state until peer intent arrives, and stale intent state is ignored so previous attempts cannot auto-complete new ceremonies.
- **Verification pending/cancel event channel**: added peer-intent signaling and ceremony coordination state so dialogs can show live "waiting for peer" indicators and complete only after fresh mutual intent.
- **Verification cancellation notification flow**: cancellation now emits bilateral security events (`Verification Cancelled`) and a sender-only confirmation event (`Cancellation Notice Sent`) when the cancel notice is successfully transmitted.

### Updated
- **Markdown temporarily removed**: markdown support has been removed for the time being.
- **Settings > Performance > CPU CCD gating and messaging**: CCD switching is now disabled unless the CPU is a supported dual-CCD AMD X3D configuration. Intel CPUs now show an explicit notice that Windows scheduling already handles core placement, single-CCD CPUs remain disabled, and dual-CCD AMD CPUs without X3D now explicitly report that no X3D CCD was detected and pinning is not beneficial for Zer0Talk's encryption/messaging workload profile.
- **Verification dialog ceremony UX**: the verify modal now remains open after local Verify, shows explicit waiting state while the peer has not yet verified, and only closes on successful mutual completion or explicit cancel/timeout outcome.
- **Security event semantics for verification lifecycle**: alerts now classify verification request/success/failure/cancel/cancel-notice states with clearer titles and icon/color intent (`Security Event: Verification Request`, `Verification Success`, `Verification Failure`, `Verification Cancelled`, `Cancellation Notice Sent`).
- **Version alignment to Alpha v.0.0.4.09**: shared project version (`Directory.Build.props`), client/relay prototype badge format (`Alpha v.0.0.4.09`), and installer `displayVersion` now align to `0.0.4.09`.
- **Contacts snapshot ordering parity**: `ContactsBridgeService` now sorts using main-contact-list parity (online-priority states first, then `LastMessageUtc` descending, then display name/UID), aligning snapshot consumers with current in-app ordering behavior.
- **Contacts UI/workflow refresh**: moved add-contact affordance into nav rail, improved contact empty states, and introduced local contact recovery action in the contacts panel.
- **Theme/readability tuning for contacts**: added per-theme `App.ContactOfflineOpacity` resources and presence-to-opacity conversion for clearer offline contact presentation.
- **Lock/logout behavior**: explicit logout path now clears remembered passphrase preference/secret before locking.
- **Auto-update UX flow**: update checks now queue persistent actionable notices and support install-now vs postpone decisions with configurable postpone hours.
- **Settings backup/update controls**: added General settings controls for contact backup retention and update postpone interval.
- **Unread delta fan-out through EventHub**: app event wiring now forwards per-peer unread count changes (`UnreadCountChanged`) into `EventHub` for transport adapters and listeners.
- **Delta payload versioning fields**: contacts delta payloads now use explicit `schemaVersion` (`DeltaSchemaVersion`), and unread count delta payloads now include `schemaVersion` (`CountDeltaSchemaVersion`) for forward-compatible contract evolution.

### Fixed
- **Verification dialog premature close regression**: fixed a stale-intent edge case where Verify could immediately complete and close the dialog before the peer verified; verification intent now uses timestamp freshness checks bounded by the ceremony timeout.
- **Main window dragbar regression**: restored expected main window drag behavior after drag helper precedence changes.
- **Queued-delivery banner accuracy**: send-failure messaging no longer incorrectly implies a peer is offline when session/presence state indicates otherwise.
- **Verification success severity mapping**: verification completion events no longer surface as warning-style alerts and now map to explicit success semantics.
- **Contact filtering resilience**: hardened contact-filter refresh/fallback behavior to prevent transient empty-list states when filtering exceptions occur.
- **Contacts snapshot UID normalization mismatch**: `ContactsBridgeService` now uses canonical case-insensitive UID normalization, fixing mixed-case `USR-` prefix handling so unread/contact snapshot joins are stable.
- **Canonical UID trim consistency**: `Contact` and `AppServices` UID normalization paths now use the shared `UidNormalization` utility to avoid future prefix/case drift across layers.
- **Obsolete popup placement API usage**: replaced `Popup.PlacementMode` with `Popup.Placement` for anchor/gravity dropdowns to remove Avalonia obsolete warnings.
- **Timeout/cancellation consistency**: tightened cancellation propagation and timeout handling in verification/update and relay-adjacent call paths.

## [0.0.4.08-Alpha] - 2026-04-02

### Added
- **NotificationService unread-state contract (phase start for UI pivot)**: introduced a canonical unread API for UI clients: `UnreadCountChanged` (per-peer count event), `UnreadSnapshotChanged` (full snapshot event), and `GetUnreadCountsSnapshot()` (current aggregate unread map keyed by normalized peer UID).
- **Unread snapshot unit coverage**: added deterministic tests for unread aggregation and clear semantics (`MarkMessageNoticeRead`, `MarkConversationMessageNoticesRead`, `MarkAllMessageNoticesRead`) to lock the new unread contract behavior.
- **Unread read-model unit coverage**: added focused tests for `UnreadStateService` snapshot behavior and `EventHub` unread snapshot fan-out, guarding the new migration contract.
- **Unread read-model service (`UnreadStateService`)**: added a dedicated snapshot facade (`GetSnapshot()` + `SnapshotChanged`) registered in `AppServices` for incremental shell/IPC adoption without coupling consumers to `NotificationService` internals.
- **Unread transport adapter service (`UnreadBridgeService`)**: added a transport-neutral unread bridge that emits stable DTO snapshots (`UnreadSnapshotDto`, `UnreadPeerCountDto`) and JSON payloads for future shell/IPC consumers.
- **Unread bridge payload versioning**: `UnreadSnapshotDto` now includes a `schemaVersion` field (`1`) so future shell/IPC consumers can safely evolve contract handling.
- **Minimal unread IPC endpoint contract**: added `UnreadIpcEndpointService` with a transport-agnostic request handler (`unread.snapshot.get` -> snapshot JSON) and JSON push notifications (`unread.snapshot.changed`) wired from typed `EventHub.UnreadSnapshotDtoChanged` updates.
- **Contacts list migration contract (Tauri slice)**: added `ContactsBridgeService` and `ContactsIpcEndpointService` with stable contacts snapshot DTO/JSON payloads and transport-agnostic command/event surface (`contacts.list.get`, `contacts.list.changed`) to support the first contacts-list shell migration slice while preserving .NET core services.

### Updated
- **Unread mutation paths now publish deterministic state updates**: message notice add/update/read-clear flows now emit unread count + snapshot updates alongside existing `NoticesChanged`, creating a stable bridge for incremental non-Avalonia UI adoption.
- **MainWindowViewModel unread synchronization path**: the viewmodel now subscribes to `UnreadSnapshotChanged` and applies unread counts directly to contact cards, reducing dependence on broad refresh churn from generic notice events.
- **MainWindowViewModel notices event handling**: generic `NoticesChanged` now refreshes invite badge state only; unread contact badge updates are sourced from unread snapshot events to avoid unnecessary full contact metadata refreshes on every notice change.
- **Unread event fan-out**: unread snapshot updates are now also bridged through `EventHub` (`UnreadSnapshotChanged`) to simplify cross-layer consumers and future external adapters.
- **Unread contract test hardening**: added `UnreadBridgeService` test coverage for DTO mapping order, event propagation from `EventHub`, and JSON payload output.
- **Unread DTO event channel**: added `EventHub.UnreadSnapshotDtoChanged` and AppServices forwarding from `UnreadBridgeService`, enabling typed unread snapshot subscribers without raw dictionary parsing.
- **Relay rendezvous invite processing hardening (Phase 2.3 start)**: client discovery loops now ACK every processed relay invite (not only successful joins) while still attempting all invites in a batch until one connects, preventing repeated replay/redelivery churn on failed invite attempts.

### Fixed
- **Delivery status visual correction**: `Delivered` messages now render as a single gray check instead of a double check, matching the current chat status visual language.
- **Unread contact-dot - definitive fix**: removed the unreliable `Panel` overlay approach entirely. The unread indicator is now a plain Border (`8×8`, white fill, `App.Accent` border) placed inside the contact card's right-column `StackPanel`, using `{Binding UnreadCount, Converter={StaticResource GreaterThanZeroConverter}}` instead of `HasUnread`. This eliminates Panel z-order/clipping fragility, cross-property notification edge cases, and release-build rendering differences that caused the dot to silently disappear. The dot now participates in normal layout flow and works across all built-in and custom themes.

## [0.0.4.07-Alpha] - 2026-04-02

### Fixed
- **Delivery status glyph ambiguity for `Sent`**: outbound `Sent` status now uses a stable single-check glyph (`\uE73E`) in `DeliveryStatusToGlyphConverter`, avoiding duplicate-looking checkmarks on certain Segoe Fluent/MDL2 fallback chains.
- **Discovered Peers byte counters could appear frozen under concurrent refresh pressure**: the live refresh cadence was increased from 2 s to 500 ms in `DiscoveredPeersWindow`, and `DiscoveredPeersViewModel.Refresh()` now snapshots peer/contact collections with retry logic to tolerate concurrent list mutation instead of silently stalling updates.
- **Unread contact-dot startup consistency**: `MainWindowViewModel` now performs an initial `RefreshContactMetadata()` immediately after contact load and runs a low-frequency (30 s) metadata refresh timer to keep unread counts aligned even when no explicit notice/session event fires.
- **Unread notice UID normalization edge case**: UID prefix trimming in `MainWindowViewModel` and `NotificationService.Messages` now uses case-insensitive `usr-` matching so unread/read transitions stay consistent across mixed-case UID forms.
- **Monitoring Summary graph activity gap**: monitoring tick logic now preserves session throughput using a synthetic fallback rate key when listening-port keying is temporarily unavailable, and `MonitoringViewModel.UpdateRates()` consumes that fallback so Summary view keeps showing live activity.
- **Unread dot diagnostic hardening (Phase 2)**: added comprehensive logging instrumentation to trace unread message flow (notice creation, query, refresh); added `ValidateContactReferences()` to detect if `FilteredContacts` items are copies vs. references; added `SynchronizeUnreadCountsToFilteredContacts()` fallback to keep unread counts in sync across collections. These changes help isolate why unread dots sometimes don't appear by enabling detailed per-step diagnostics in logs.
- **Unread dot behavior hardening for background conversations**: incoming messages for the currently open contact are no longer flagged unread, while incoming messages for non-focused contacts now set an immediate unread indicator on that contact card; notification presence-evaluation fallback also keeps notice-center storage enabled so unread state is not dropped on error paths.
- **Unread indicator persistence semantics**: unread indicators are no longer auto-cleared when local presence transitions to Online; unread reconciliation now remains sticky for non-selected contacts and clears when that contact is actually opened, matching expected "show until read" behavior.
- **Canonical message-flow reset (Phase 1)**: inbound read/unread behavior now respects window readability (active, visible, not minimized). Selected-contact messages are only auto-read when the window is truly readable; otherwise they remain unread. Contact unread badges are now reconciled directly from `NotificationService` unread state to reduce competing side-effects.
- **Canonical message-flow reset (Phase 2)**: notification-center click handlers no longer directly mark message notices as read. Conversation open/read logic is now the canonical clear path, reducing duplicate side-effects and preventing premature unread-dot disappearance.
- **Canonical message-flow reset (Phase 3)**: delivery/read-receipt event handlers are now scoped to outbound messages for the expected peer (not message-ID-only matches). Active open conversations now send immediate read receipts for newly auto-read incoming messages, keeping read-receipt semantics aligned with real read visibility.
- **Canonical message-flow reset (Phase 4)**: removed remaining local presence-to-message coupling from the main window status path. Presence changes now affect interruption/presence state only and do not invoke message read/unread mutation hooks.
- **Canonical message-flow reset (Phase 5)**: delivery-status rendering contract was normalized so `Read` uses a single accent check consistently across converter/template paths, preventing fallback or alternate binding paths from reintroducing double-read-check visuals.
- **Canonical message-flow reset (Phase 6)**: added deterministic unit coverage for delivery-status rendering and unread-badge property semantics. New tests lock `Read` glyph contract (single-check) and enforce unread badge change notifications (`UnreadCount` + `HasUnread`) to reduce regression risk.
- **Canonical message-flow reset (Phase 7)**: removed unused legacy message-read helper paths from `MainWindowViewModel` that could mass-clear unread state outside canonical conversation-open/read flow, reducing future regression surface while preserving explicit notification-center "mark all" behavior.

## [0.0.4.06-Alpha] - 2026-03-21

### Fixed
- **Relay: dead active sessions now cleaned proactively**: the relay cleanup loop (every 5s) now sweeps `_active` sessions where TCP is dead, preventing ghost sessions from lingering indefinitely. Previously dead active sessions were only cleaned lazily when a new pairing attempt for the same key arrived.
- **Relay: escalating backoff for offline contacts**: clients now apply escalating backoff (30s → 60s → 120s → 5min cap) when relay pairing repeatedly fails for a peer (peer offline, never joins). Previously a flat 6-second backoff caused relentless relay churn, OFFER spam, and 1000+ federation lookup attempts for peers that were simply offline. Backoff clears instantly when a relay connection succeeds.

## [0.0.4.05-Alpha] - 2026-03-17

### Removed
- **Private chat rooms / hosted server feature**: removed entirely from both the client and the relay server. The feature (persistent accounts, `ROOM-*` protocol, group key management, server-routed messaging, S2S federation) was out of scope for a P2P chat app and introduced unjustifiable infrastructure complexity and attack surface. All dedicated files (`RoomService`, `RoomKeyStore`, `RoomKeyCrypto`, `RoomsWindow`, `RoomsViewModel`, `ServerAccountService`, relay-side `HostedServerHost`, `RoomRepository`, `UserRepository`, `RoomFederationManager`, `ServerDatabase`, `RoomMessageQueue`) are deleted. Shared files (`AppSettings`, `AppServices`, `MainWindow`, `RelayConfig`, `RelayHost`, `RelayConfigStore`) are cleaned of all room/hosting references. `Microsoft.Data.Sqlite` and `Sodium.Core` packages removed from the relay server binary. `DataDirectory` config field is retained (used for the moderation audit log).

### Added
- **Blocked Users section in Settings → Network**: users can now manually block any peer by UID from the Settings panel - no longer requires the peer to be online in the Discovered Peers window. A text entry + Block button adds entries to `PeerManager`'s block list; a scrollable list shows all currently blocked peers with per-row ✕ remove buttons and a Clear All button. Entries persist across sessions via the existing block-list storage. `NetworkViewModel` gains `NewBlockedPeer` INPC property, `AddBlockedPeerCommand`, and `AddBlockedPeer()` method; `SettingsViewModel` proxies both to the outer surface.
- **Spoiler support in MarkdownParser / MarkdownRenderer pipeline**: `SpoilerInline` node added to `RenderModel`; `MarkdownParser.ConvertInline()` now uses `SpoilerTokenizer.Tokenize()` in the `LiteralInline` case to emit `SpoilerInline` nodes for `||text||` segments instead of a flat `TextInline`. `MarkdownRenderer.RenderInline()` handles `SpoilerInline` by rendering a black-on-black `Run` mask. `RenderParagraphAsTextBlock()` wires a `PointerPressed` handler that toggles all spoiler segments revealed/hidden by re-rendering from the model nodes - consistent with the legacy `ZTalkMarkdownViewer` spoiler path.
- **Stale TODO comment cleanup**: removed or replaced 7 stale TODO markers across `SettingsViewModel.cs`, `SettingsService.cs`, `Message.cs`, `MarkdownParser.cs` (HtmlInline dead case + image TODO), `ThemeEngine.cs` (FullEngine stub log), and `ThemeService.cs` (per-window override). All replaced with accurate annotations or removed outright.
- **Pinned Messages panel in chat**: a pin icon button (📌, no label) appears in the chat header next to the Burn Conversation button. Clicking it opens a collapsible panel above the chat canvas listing all messages pinned in the current conversation. Each entry shows the message content (1-line, truncated) plus an **Unpin** button - the second way to unpin alongside the existing action-bar toggle. The panel closes via the ✕ button or by clicking the pin icon again. `MainWindowViewModel` gains `IsPinnedPanelOpen`, `TogglePinnedPanelCommand`, `PinnedMessages`, `HasPinnedMessages`, and `RefreshPinnedMessages()` - called after every pin-toggle and timeline rebuild so the list stays current.
- **Glowing star badge on starred messages**: the star indicator shown next to a starred message's timestamp now displays in gold (`#FFD700`) with a golden drop-shadow glow effect, making starred messages immediately recognisable at a glance.
- **Starred messages section in Notification Dropdown → Messages tab**: opening the notification panel and switching to the Messages tab now shows a "Starred" section (below unread notices) listing all starred messages in the current conversation. Each entry has a gold glowing star, sender label, message preview, timestamp, and a one-click **Unstar** button - the second way to unstar alongside the action-bar toggle. Clicking an entry navigates to the conversation and closes the panel.
- **Action-bar tooltip clarity**: the Pin and Star hover-bar buttons now show `"Pin / Unpin"` and `"Star / Unstar"` as tooltips, surfacing their toggle nature.
- **Glowing pulsing unread badge on contact cards** *(experimental - still in testing, may not function correctly)*: the unread message count pill now has a soft blue glow (`BoxShadow`) and a 1.5 s opacity pulse (full → 45% → full, infinite), making new-message indicators clearly visible at a glance. Implemented via the new `unread-badge` style class in `ThemeSovereigntyBase.axaml`. **Redesigned as a corner dot**: the number pill has been replaced by a 10 × 10 px glowing dot (`Border.unread-dot`, `CornerRadius=5`) overlaid in the absolute upper-right corner of the contact card via a `Panel` wrapper, with a 1.4 s accent-coloured glow + pulse animation. The dot is only visible when `HasUnread` is true, which is cleared automatically when opening the conversation (`LoadConversation` → `MarkConversationMessageNoticesRead`), so contacts currently being chatted with never show the dot.

### Updated
- **Search converted to floating dropdown card**: the always-visible search bar in the chat header is replaced by a magnifying-glass button (🔍) that opens a floating card overlay (`ChatSearchPopup`, `MinWidth="420"`, light-dismiss). The card contains the search `TextBox`, Previous / Next / Clear match buttons, result-status label, and conversation-filter `ComboBox`. No dedicated layout row is consumed; the chat canvas always fills the full available height.
- **Pinned Messages converted to floating dropdown card**: the inline pinned-messages panel that expanded inside the chat area - pushing the message canvas down - is replaced by a floating card overlay (`PinnedDropPopup`, `Width="360"`, `MaxHeight="320"`, light-dismiss) anchored to a dedicated pin 📌 button in the chat header. Clicking the pin icon toggles the card open/closed; the card shows the full `PinnedMessages` list with per-entry **Unpin** buttons and a header-row close button. The message canvas is never displaced.
- **Settings → Network → Detected Relays panel** - full rework: configured relay addresses now appear at the top with a **Config** badge, showing user-set DNS names (e.g. `zer0talk.duckdns.org:443`) instead of only raw IPs; virtual adapter IPs (VMware VMnet1/VMnet8, Hyper-V vEthernet, Loopback) and APIPA/link-local addresses (169.254.x.x) are filtered out of LAN beacon results; the RadioButton row is replaced with a compact **Show** label + ComboBox (All / Config / LAN / WAN); `HasDiscoveredRelays` now correctly hides the placeholder when entries are present (fixed PropertyChanged propagation from `NetworkViewModel` to `SettingsViewModel`).
- **Discovered Peers window - purpose-built real-time ViewModel**: the window now uses a new, self-contained `DiscoveredPeersViewModel` (`ViewModels/DiscoveredPeersViewModel.cs`) instead of borrowing a `NetworkViewModel` instance that was baked for the Settings panels. The new VM owns its own `Attach()` / `Detach()` lifecycle, subscribes directly to `SessionCountChanged` and `PeersChanged` on open/close, runs a 2 s byte-counter timer, and drives a `SyncPeers` diff against its own `ObservableCollection<Peer>`. All peer filtering, sorting, country-code derivation, and action commands (`Block`, `Unblock`, `Remove`, `Refresh`) live in the one file with no Settings coupling whatsoever. `DataContext` is assigned in code-behind at construction (not via an XAML inline instance), so Avalonia's DataContext timing issue is eliminated.
- **Discovered Peers window - live byte counters**: `AeadTransport` now tracks bytes written and read via `Interlocked.Add` counters exposed as `TotalBytesWritten` / `TotalBytesRead`. `NetworkService.GetSessionBytes(uid)` exposes per-session counters. The Peers model gains `BytesIn` / `BytesOut` INPC properties populated on each refresh. New **Bytes In** and **Bytes Out** columns in the Discovered Peers table show human-formatted values (B / KB / MB / GB) via the new `BytesFormatter` converter.
- **Discovered Peers window - LAN icon**: peers connected via a private LAN address (10.x, 172.16-31.x, 192.168.x, 169.254.x, loopback) now display a 🖥️ desktop computer emoji instead of a country flag or globe. The `Peer.IsLan` property (populated at refresh time) drives the branch. Tooltip text reads "Local Area Network".
- **Discovered Peers window - always-on live updates**: the window no longer requires the "Auto" checkbox to update. It now subscribes to `SessionCountChanged` (instant update on connect/disconnect) and `PeersChanged` (instant update on peer list changes), with a 2 s background timer used only for byte-counter polling. The Auto checkbox has been removed from the toolbar. Subtitle text updated to reflect the live behavior.
- **Discovered Peers window - column rework**: removed the Public Key and Node columns (which added visual clutter with no actionable value) and replaced them with a **Mode** badge ("Direct" / "Relay" / "-") showing how the app is currently connected to each peer. UID column is now stretch-width with ellipsis trimming. `Peer.ModeLabel` property added and wired from `GetConnectionMode` at each refresh cycle. `BytesFormatter` converter added to `Utilities` for future Rx/Tx display.
- **RelayForwarder buffer allocation**: relay pipe sessions now rent buffers from `ArrayPool<byte>.Shared` instead of allocating a new `byte[]` per session, eliminating per-session heap allocation and reducing GC pressure under load.
- **RelayForwarder write path**: removed redundant `FlushAsync` calls from the copy loop; `TCP_NODELAY = true` is already set on all relay sockets, so explicit flushes were no-ops.
- **Relay pair-wait EWMA** (client): initial relay pair-wait estimate lowered from 45 s to 20 s, cutting worst-case wait time on first relay connection.
- Settings → About → Privacy Policy button now opens the in-app `PrivacyPolicyDialog` instead of shell-opening `Disclaimer.md`. The dialog persists the user's acceptance and "do not show again" preference to `AppSettings`.
- Title bar drag-bar separator between the Logout button and the Minimize button replaced: the horizontal `<Separator/>` (which rendered incorrectly as a short horizontal bar) is now a `<Border Width="1" Height="18">` vertical rule, matching the visual intent.
- Settings panels (Appearance, Hotkeys, Debug, Performance, Accessibility, About, Network, Danger Zone, Logout) normalized to the `Settings > General` layout template: consistent `general-card` borders, `general-section-title` text style, and `general-divider` separators throughout. Panels that lacked a top-level section header (About, Danger Zone, Logout) now have one.
- Settings > Performance: removed Enforce RAM Limit and Enforce VRAM Limit UI controls. These settings are too coarse to be reliably beneficial and risk degrading performance on most systems; the underlying ViewModel/settings fields are preserved for compatibility.
- Settings > Performance > CPU: added guidance note to the CCD Affinity selector explaining that Auto is recommended for most users, and explaining that Zer0Talk's encryption/messaging workloads are cache-intensive so the 3D V-Cache die is the better target (which Auto already selects when detected).
- Settings > Performance > Simulate CCD Configuration (Debug only): card now uses half-width layout (`MaxWidth=340`, left-aligned) to reduce visual footprint.
- Settings > Performance > CPU: card narrowed to `MaxWidth=480` - content fits comfortably and the guidance note wraps earlier at the smaller width.
- Settings > Debug Tools > Log Maintenance: "Purge All Logs" now surfaces a settings-panel toast on success (`Purged N log file(s)`) and explicit failure (`Failed to purge logs: …`). Previously the toast was wired to an unbound property and silently discarded.
- Logging: presence-mode, presence-error, and presence-decision diagnostic entries rerouted from `ui.log` to `network.log`. UI.log is now used exclusively for visual/interaction events; presence state is a network-layer concern.
- Manual `Check for Updates` now posts an immediate `Checking for updates...` notice before network resolution and explicitly reports `You are already up to date` when no newer version is found.
- Client and Relay auto-follow/jump-to-latest flows now use eased smooth scrolling when enabled, with immediate snap fallback when disabled.
- Client main chat canvas (`ChatScroll`) keeps native mouse-wheel behavior (including flywheel/fast-scroll mice) and uses smooth scrolling only for programmatic follow/jump transitions.
- Client and Log Viewer jump controls are now icon-only (tooltip-first) and themed entirely through app resources for compatibility with built-in and custom themes.
- Added localization keys for jump tooltips (`MainWindow.JumpToLatest`, `LogViewer.JumpToBottom`) across shipped language files.
- Client wheel smooth scrolling now applies acceleration-based delta handling when enabled to preserve inertia wheel behavior while avoiding stutter/fight.
- Contact card "Encrypted" text badge replaced with a padlock icon glyph (MDL2 `E72E`) with tooltip, reducing visual noise.
- "Lock / Logout" title bar button renamed to "Logout" with a power button icon (MDL2 `E7E8`); updated across all 10 localization files.
- Contact list hover/selection/focus visuals fully purged of Fluent default blue; all states now use theme-owned resources (`App.Border`, `App.ItemHover`, `App.ItemSelected`, `App.Accent`).
- Added missing localization keys for new contact list UX features (`ViewVerificationHistory`, `SearchContacts`, `ConnectionDirect`, `ConnectionRelay`) and backfilled missing `StatusBar.*` keys across all 9 non-English locale files.
- Fluent `SelectionIndicator` and internal `Rectangle` elements hidden inside ContactsList `ListBoxItem` template across all themes via NeutralMetrics.

### Fixed
- **Unread dot on contact cards disappeared as soon as the contact came online**: `HandleContactCameOnline` called `MarkConversationMessageNoticesRead` whenever a peer's presence changed to Online - clearing all of that peer's unread message notices before the user ever opened the conversation. The dot would appear briefly on message arrival, then vanish the instant the sender connected. Fixed by removing the erroneous `MarkConversationMessageNoticesRead` call; notices now persist until `LoadConversation` clears them when the user actually opens the chat.
- **Unread dot disappeared when user status was Away/Idle/DND/Invisible**: messages arriving in the open conversation were only marked read when `IsSelfOnline()` returned true, so under any other presence mode the dot kept reappearing even though the conversation was visible. Removed the `isSelfOnline` guard - if the conversation is open the message is being seen regardless of the user's presence status.
- **Unread dot reappeared after already-read messages were re-delivered**: the `AddOrUpdateMessageNotice` update path set `IsUnread = isUnread` unconditionally, which allowed a duplicate delivery (retransmit or reconnect replay) to flip a read notice back to unread and re-light the dot. Changed to `IsUnread = existing.IsUnread && isUnread` so a notice that was already marked read cannot be un-read by an incoming update.
- **Muted contacts produced no unread dot**: `PublishMessageNotification` returned early on mute before ever calling `AddOrUpdateMessageNotice`, preventing the notice - and therefore the dot - from being created at all. Muted contacts now still receive a notice (dot appears) but audio playback and desktop toast are suppressed, giving mute its intended "silent" behaviour without hiding the indicator.
- **Unread dot appeared dim on first show**: the `Border.unread-dot` style had no explicit `Opacity` setter before its pulse animation, so the first frame could start mid-cycle at 30% opacity. Added `<Setter Property="Opacity" Value="1"/>` to ensure the dot is always fully visible the moment it becomes visible.
- **Message status stuck at "Sending" after peer comes back online**: `OutboxService.DrainAsync` successfully sent queued messages and removed them from the outbox but never advanced their `DeliveryStatus` from `Pending` ("Sending…" clock icon) to `Sent`. Root cause: no callback existed for the drain success path. Fixed by adding a `static event Action<string, Guid> OutboxService.MessageSentFromOutbox` fired after each successful chat-frame write; `MainWindowViewModel` subscribes to it and updates both the in-memory `Message` object and the persisted `.p2e` conversation file, exactly mirroring the existing `ChatMessageDeliveryAcked` (`Sent → Delivered`) path.
- **Unread badge never appeared on contact cards**: `AppServices.Notifications.NoticesChanged` fired every time a message notice was added or removed, but the handler only called `RefreshHasPendingInvites()` - it never called `RefreshContactMetadata()`. As a result `Contact.UnreadCount` was never updated when messages arrived (only on `SessionCountChanged` and `ContactManager.Changed`), so `HasUnread` was always false and the badge was always hidden. Added `RefreshContactMetadata()` to the `NoticesChanged` handler so badge counts update immediately when a new message notice lands.
- **Toggle Contacts button restored**: `ToggleLeftPanel_Click`, `CollapseBothInstant`, and `NormalizeCentralLayout` all guarded against `ColumnDefinitions.Count >= 6` - a stale check from when a right diagnostics panel occupied two additional `BodyGrid` columns. After the notification panel was converted to a dropdown, `BodyGrid` was reduced to 4 columns and the guard always failed, silently preventing the toggle from doing anything. All three functions updated to `Count >= 4`; references to the removed columns [4] and [5] removed.
- **Notification dropdown - entry width consistency**: Invite, Alert, and Security-Event entries in the notification dropdown now all stretch to fill the available card width (`HorizontalAlignment=Stretch`, `MinWidth=300`), matching the already-normalized Messages tab entries and eliminating narrow/misaligned cards across all three tabs.
- **Privacy Policy dialog - "View Full Policy on GitHub" URL corrected**: all references to the policy URL updated from `.../blob/main/PRIVACY-POLICY.md` to `.../blob/main/docs/PRIVACY-POLICY.md` to match the actual file location in the Releases repo. Fixed in `PrivacyPolicyDialog.axaml` (display text), `PrivacyPolicyDialog.axaml.cs` (`Process.Start` href), and both canonical-URL references inside `docs/PRIVACY-POLICY.md` itself.
- **Privacy Policy dialog - scroll area clipped the GitHub button**: the scrollable content `StackPanel` now has a 48 px bottom margin so the "View Full Policy on GitHub" button and URL can be scrolled fully into view above the footer stripe.
- **`RELAY-PEERS` includes federation-discovered relays**: clients requesting the `RELAY-PEERS` list now receive both statically configured peers *and* any relays discovered through the federation mesh, allowing client relay pools to grow transitively through the network without manual reconfiguration.
- **Pending session TTL extended to 90 s** (`RelayConfig.PendingTimeoutSeconds` default 60 → 90): gives slow or mobile peers more time to complete the relay pairing handshake before the pending slot is reclaimed.
- **Notification Drop Panel**: the Notifications panel has been converted from a side panel into a Discord-style dropdown card anchored to the bell icon in the title bar. Clicking the bell opens a floating card (340×480) with three tab buttons - Invites, Messages, and Alerts - at the top. The active tab is highlighted with the accent colour. Light-dismiss closes the panel. The right-column slot in the main layout has been removed, giving the chat area the full remaining width at all times.
- **Community relay list (Phase 3A)**: a curated list of community-maintained relay addresses is now baked into the app as an embedded resource (`Assets/Data/default-relays.json`). The Settings → Network → Relay section displays these entries in a new "Community Relays" card, each with a **Use** button that instantly sets the listed address as the primary relay. No manual copy-pasting required for first-time setup.
- **RELAY-PEERS gossip (Phase 3B)**: clients now send a `RELAY-PEERS` command to each connected relay after successful registration and merge the returned peer relay addresses into the candidate pool. This allows relay operators to advertise sibling relays via their `PeerRelays` config list, and new clients automatically discover additional endpoints without any manual configuration. Gossip runs in the background and does not block registration.
- **Contact-priority relay (Phase 4)**: the app now remembers which relay endpoint successfully connected you to each contact (`Contact.PreferredRelay`, persisted). On subsequent connection attempts the preferred relay is sorted to the front of the candidate list so the fastest proven path is always tried first. The preferred relay is updated automatically whenever a new relay session succeeds.
- **Relay audit fixes (Phase 0)**: `FederationSyncInterval` now respects `FederationSyncIntervalSeconds` from config instead of a hard-coded 60 s; dead `LookupAttemptsPerPeer` constant removed; `MaxFederationPeers` cap enforced in `ConnectToPeerAsync`; federated OFFER forwarding made fully awaitable (no more fire-and-forget); moderation actions now written to a persistent JSONL audit log (`relay-data/moderation-audit.jsonl`).
- **Cross-relay session bridging**: clients registered on different federated relay servers can now communicate transparently. When a session is queued and cannot be paired locally, the relay queries peer relays (RELAY-SESSION-QUERY), establishes a bidirectional TCP bridge (RELAY-BRIDGE), and pipes both clients' streams through it - end-to-end encryption is preserved.
- **Federation OFFER forwarding**: when an OFFER targets a UID not registered on the local relay, the relay automatically forwards the invite to the peer relay hosting that UID via RELAY-OFFER. Invites follow the user across federation boundaries.
- **Persistent inter-relay TCP connections**: relay federation health checks and directory sync now reuse a long-lived, auto-reconnecting TCP connection per peer relay (`PersistentFederationConnection`) instead of creating a new connection for every command, reducing federation overhead.
- **Parallel federation directory lookup**: user lookups across federated peers now use a fan-out/race pattern (`ParallelLookupAsync`) - all peers are queried simultaneously and the first hit wins, replacing the previous sequential scan.
- **Federation peer auto-reconnect**: when a federation peer fails 3+ consecutive health checks, the relay schedules a reconnect attempt (rate-limited to once per 60 s) rather than waiting for the next health-check cycle.
- **Happy Eyeballs relay candidate selection** (client): when connecting to a relay, candidates are tried in parallel with a 250 ms stagger between each. The first successful connection wins and all others are cancelled, cutting median relay connection time on multi-relay deployments.
- **LAN-discovered relays included in candidate pool**: relay servers discovered via UDP beacon (`RLY|token|port` broadcast) are now added to `BuildRelayCandidates()` alongside explicitly configured and gossip-discovered relays. The existing health-score + distance sort naturally ranks nearby LAN relays higher than remote ones.
- **Invite-source relay coordination**: `TryConnectViaRelayInviteAsync` now accepts the relay that delivered the POLL invite as an explicit `inviteSourceRelay` parameter. This relay is promoted to the front of the candidate list, ensuring Client B connects to the same relay where Client A is already queued - eliminating the coordination mismatch where both sides connected to different relays and never paired. The invite path also switches from a sequential fallback loop to Happy Eyeballs (parallel race with 250 ms stagger) for faster pairing.
- **Health score in relay token resolution** (client): relay candidates used for session token lookup are now sorted by health score (success rate / latency EWMA) in addition to distance, biasing resolution toward the healthiest relay.
- **New relay federation protocol commands**: `RELAY-SESSION-QUERY` (check if a pending session exists on a peer), `RELAY-BRIDGE` (claim a pending session and install a raw-pipe bridge from the peer), `RELAY-OFFER` (forward a rendezvous invite across relay boundaries).
- Privacy Policy dialog (`PrivacyPolicyDialog`): scrollable, in-app policy display with a "View Full Policy on GitHub" link, an "I have read and understand the Privacy Policy" acceptance checkbox (required before Close is enabled), and a "Do not show this dialog again" checkbox. Dialog is mandatory on first run (title-bar close and Escape blocked until accepted) and re-openable from Settings → About with full dismiss/re-accept control.
- Privacy Policy document (`docs/PRIVACY-POLICY.md`): authoritative policy covering data storage, identity, messaging, relay zero-knowledge guarantees, no-telemetry stance, intentionally absent features, data deletion, and legal compliance. Matches the in-app dialog content exactly.
- `AppSettings.PrivacyPolicyAccepted` and `AppSettings.DoNotShowPrivacyAgain` fields: persist first-run acceptance and do-not-show preference across sessions.
- First-run privacy policy show hook in `App.axaml.cs` (`ShowMainWindow`): after main window opens, checks `DoNotShowPrivacyAgain`; if false and window is not hiding to tray, shows the mandatory dialog and saves the result.
- Message delivery status indicators on outbound messages: clock (pending), single checkmark (sent), two gray checkmarks (delivered - peer device received via `0xB5` ACK), two accent-colored checkmarks (read - peer opened the conversation, `0xB7` read receipt received). Status persisted to disk and restored on conversation load. `Read` state added to `MessageDeliveryStatus` enum; `NetworkService` handles inbound `0xB7` frames and exposes `SendReadReceiptAsync`; `LoadConversation` fires best-effort read receipts to the peer for all their incoming messages on open. Delivery visual updated: a `Panel` with two conditional `TextBlock`s (gray for Pending/Sent/Delivered, accent-colored for Read) replaces the single static `TextBlock`.
- `Settings > General` toggle: `Enable smooth scrolling` to control animated scrolling behavior in client log/chat surfaces.
- Relay settings toggle: `Enable smooth scrolling` to control animated scrolling in Relay Console and Probe Audit views.
- Client chat `Jump to latest` control now includes an unread counter badge when new messages arrive while scrolled away from bottom.
- Log Viewer `Jump to bottom` control now includes an unseen-entry counter badge while paused away from latest logs.
- Contact list selection indicator: theme-colored accent bar on the left edge of each contact card (visible on all items, highlighted on selected).
- Contact list search/filter bar: real-time text filtering by display name or UID above the contact list.
- Last message preview on contact cards: single-line truncated preview of the most recent message with timestamp.
- Unread message badge on contact cards: per-contact unread count pill (accent-colored) displayed on the right side.
- Connection mode indicator on contact cards: icon showing whether a peer is connected via direct (globe) or relay (sync) connection.
- Smart contact list sorting: contacts ordered by online presence first, then by last message time descending, then alphabetically.
- Verification history dialog: "View history" link on profile card opens a modal with full verification event details (replaces inline list).
- **Settings View performance: UI-thread disk I/O on every peer-list change** (`SettingsViewModel.cs` / `NetworkViewModel`): `RefreshLists()` contained three synchronous `Logger.Log()` file-write calls that executed on the UI thread (via `Dispatcher.UIThread.Post`) on every peer-list rebuild. Since `PeersChanged` triggered an unthrottled, unsuppressed `RefreshLists()` for every event, continuous peer activity caused repeated blocking file I/O inside Avalonia's render loop, producing visible jank immediately after opening the Settings panel. All three `Logger.Log` calls removed from `RefreshLists()`; two additional debug-log calls removed from the `PeersChanged` handler.
- **Settings View performance: `PeersChanged` fired `RefreshLists()` unthrottled on every event** (`SettingsViewModel.cs` / `NetworkViewModel`): the `PeersChanged` handler was posting `RefreshLists()` - a full LINQ sort + collection diff + per-peer country code lookup - directly to the UI thread with no rate-limiting, in addition to calling the throttled `NotifyNetworkStatus()` delegate. Under any rapid peer change (connect, disconnect, re-announce), every event caused an immediate full rebuild regardless of how fast events arrived. Fixed by routing `RefreshLists()` through a new `GetUiThrottled` gate (`NetworkViewModel.RefreshLists.throttle`, 500 ms debounce) so burst peer events collapse to a single rebuild per half-second.
- **Settings View performance: `RefreshDiscoveredRelays()` ran every 500 ms indefinitely** (`SettingsViewModel.cs` / `NetworkViewModel`): `_uiPulseHandler` (subscribed to the 500 ms `UiPulse` tick) called `RefreshDiscoveredRelays()` unconditionally on every tick for the entire lifetime of the app after Settings was first opened. `RefreshDiscoveredRelays()` queries LAN relay discovery, iterates relay config entries, and diffs an `ObservableCollection` - all at 2 Hz forever. Added a 5-second cooldown check (`_lastRelayRefresh` DateTime field) so relay discovery rebuilds fire at most once every 5 s.
- **Settings View performance: `NetworkViewModel` event subscriptions leaked across app lifetime** (`SettingsViewModel.cs`): `NetworkViewModel` previously had no `Dispose()` method - event subscriptions (`PeersChanged`, `UiPulse`) were only released in a GC finalizer, which could run arbitrarily late or never. `SettingsViewModel.Dispose()` did not call any cleanup on the inner `NetworkViewModel`. Replaced the finalizer with a proper `Dispose()` method on `NetworkViewModel` that unsubscribes `_peersChangedHandler` and `_uiPulseHandler` and unregisters both UI throttle keys; `SettingsViewModel.Dispose()` now calls `_networkVm?.Dispose()` via the backing field (avoids lazy-creating a VM just to dispose it).
- **WAN peer discovery: LOOKUP timeout too short for federated relay resolution** (`WanDirectoryService.Protocol.cs`): the client's per-relay read timeout for `LOOKUP` responses was 4 s, but a relay's own federated fan-out (`ParallelLookupAsync` → `QueryPeerForUserAsync` → `SendCommandAsync`) has its own 4 s timeout per peer. With TCP connection overhead the relay could legitimately take 4+ s to respond, causing the client to silently treat a valid federated hit as a miss. Timeout increased 4 s → 8 s.
- **Discovered Peers window: live updates broken after any peer is re-discovered** (`PeerManager.cs`, `DiscoveredPeersViewModel.cs`): `PeerManager.SetDiscovered` was replacing existing `Peer` objects with brand-new instances (`map[norm] = p`) instead of updating the existing objects in-place. The `DiscoveredPeersViewModel.Peers` `ObservableCollection` held references to the old objects; subsequent `Refresh()` calls fired INPC on the new objects (from `_peerManager.Peers`) that nothing in the UI was bound to - so all updates were silently discarded. Fixed by updating existing peer objects in-place in `SetDiscovered` (preserving object identity), plus a defensive check in `SyncPeers` that replaces any stale object reference when UIDs match but `ReferenceEquals` is false.
- **Discovered Peers window: Bytes In / Bytes Out columns always showed "0 B"** (`NetworkService.cs`, `Models/Peer.cs`): `GetSessionBytes` returned `(0L, 0L)` when no AEAD session existed for a peer, and `BytesFormatter` rendered `0L` as `"0 B"` - making peers with no session visually identical to peers with an active session that hasn't transferred data yet. Changed the no-session sentinel to `(-1L, -1L)`, which `BytesFormatter` correctly renders as `"-"`, clearly distinguishing "no session" from "session with no data". `Peer.BytesIn` / `Peer.BytesOut` default to `-1L` so the initial render shows `"-"` before the first `Refresh()` fires (previously defaulted to `0L`).
- **WAN peer discovery: outer LOOKUP cancellation window too short** (`NetworkService.cs`, `ContactRequestsService.cs`): both call sites wrapped `LookupPeerAsync` in a 5 s `CancellationTokenSource`. With the 4 s inner read timeout, a single slow relay consumed the entire outer window and suppressed all subsequent relay candidates. Outer window widened 5 s → 12 s to give sequential relay iteration enough time.
- **`ForceSeedBootstrap` toggle had no effect** (`WanDirectoryService.Protocol.cs`): `GetCandidateRelayEndpoints` had an empty `if (!settings.ForceSeedBootstrap && ...)` block - seeds were unconditionally appended regardless of the setting. Fixed: when `ForceSeedBootstrap=false` and an explicit relay is configured, seed nodes are omitted. When `ForceSeedBootstrap=true` or no explicit relay is set, seeds are included. The "Always use seed nodes" UI toggle now works as labeled.
- **Relay handshake TCP resource leak** - `TryConnectViaRelaySessionAsync` now calls `relayClient.Close()` in all three handshake-failure paths (parse failure, OperationCanceledException, general exception) before returning `false`. Previously the `TcpClient` was abandoned un-disposed; eventual GC collection would send a TCP RST, appearing on the relay side as a spurious stream error.
- **Relay 95-byte early-close bug**: the relay forwarder (`RelayForwarder.CopyAsync`) treated a graceful connection close after forwarding fewer than 100 bytes as a hard error, which happened to fire on every relay ECDH handshake (4-byte header + 91-byte P-256 SPKI = 95 bytes). This caused the relay to tear down both peer connections right as the handshake completed, leaving the waiting client with a `"closed early (95 bytes)"` log and a broken session. Fix: the early-close guard removed; graceful EOF now always results in a clean loop break.
- **Settings auto-save**: settings changes are now saved automatically 700 ms after the last property change. The "You Have Unsaved Changes" banner no longer requires a manual Save click; it still appears briefly and clears once the debounced save completes.
- **Discovered Peers - refresh button removed**: the ⟳ toolbar button has been removed. The window receives live updates via event subscriptions and a 2-second polling timer, so a manual refresh is redundant.
- **Discovered Peers window - selection lost on auto-refresh**: the 2 s timer now snapshots selected peer UIDs before triggering the collection diff and restores selection by UID after the refresh completes, so multi-selected rows are no longer deselected by every timer tick.
- **Monitoring graph - relay and outbound sessions now tracked**: the traffic graph previously showed all-zero rates for relay-connected and outbound sessions because the port-stats counter only covered inbound listener connections (via `CountingStream`). `GetAllSessionBytesSnapshot()` was added to `NetworkService`; the monitoring `Tick()` now sums plaintext bytes across every active `AeadTransport` session, computes a per-interval rate, and merges it into the TCP series, so the graph lights up for all connection modes.
- **Notification drop panel - Alerts not showing on first open**: two bugs caused alerts to appear blank until the user navigated away and back. (1) A null-dereference on `NotificationItem.Title` in the LINQ filter inside `RenderAlertsPanel` threw silently, short-circuiting the entire render. Fixed with a null-safe call (`Title?.Contains(...) == true`). (2) All three `Render*Panel` methods guard against the popup being closed, but the initial render call in `AttachRightPanelEventHandlers` ran *before* `popup.IsOpen = true`, so the guard killed it every time. `ToggleNotifDrop_Click` now renders the active panel immediately after setting `IsOpen = true`.
- **Relay restart leaves stale sessions**: `RelayHost.Stop()` now calls `RelaySessionManager.Reset()` (closes all active + pending sessions, clears recentFailures), clears the in-memory directory, clears `_invitesByTarget`, clears `_firstArrivalBySession`, and drains block lists. Prevents "already active" / "already queued" rejections immediately after an operator-initiated restart.
- Relay audit: `UnknownPendingTimeout` (20 s hard-coded) was evicting Phase-2 protocol sessions (UID-less `RELAY <sessionKey>`) before the client's adaptive pair-wait timeout (up to 60 s) expired, causing silent pairing failures. Timeout now always uses the operator-configured `PendingTimeoutSeconds` for all clients.
- Relay audit: client now logs specific, actionable messages for distinct relay `ERR` codes (`cooldown`, `rate-limit`, `blocked`, `capacity`, `already-active`, `already-queued`) instead of a single generic "Relay pairing failed" entry. `cooldown` and `rate-limit` responses also insert a 3.1 s back-off delay before returning to prevent immediate re-hammering.
- Relay audit: `CleanupLoopAsync` now logs cleanup exceptions instead of silently swallowing them; cleanup loop continues running regardless.
- Relay audit: TCP keepalive idle time, probe interval, and retry count now configured explicitly on all relay server and relay client sockets (30 s idle, 10 s interval, 3 retries) so half-open connections (remote crash without FIN) are detected in ≤60 s instead of the Windows OS default of 2 h.
- Memory efficiency: bounded link preview cache growth with periodic TTL/size pruning to prevent long-session heap buildup from large numbers of unique preview URLs/images.
- Relay memory efficiency: added stale-entry pruning in relay rate limiter state tables so scanner/high-churn keys do not accumulate indefinitely.
- Relay memory efficiency: invite long-poll signal objects are now tracked with TTL and disposed during prune/UNREG/stop cleanup to prevent semaphore object buildup.
- Added explicit manual-update diagnostic breadcrumbs (`start`, `feed-unavailable`, `up-to-date`, `update-available`, `canceled`, `failed`) in `AutoUpdate` logs to make post-release updater triage faster.
- Fixed wheel-scroll fighting on high-inertia mice by removing forced animated wheel interception from chat scrolling.
- Fixed "Clear All Alerts" in Notification Center not clearing warnings and other alerts that have an origin UID (e.g. connection warnings).
- Fixed contact profile card showing "No verification events yet" after verification completes; profile now forces a full property refresh on open so verification history, fingerprint, and verified-on date always reflect current state.

## [0.0.4.04-Alpha] - 2026-03-04

### Added
- Theme Editor now includes a one-click `Normalize Themes` action to migrate on-disk custom/imported `.zttheme` files to the current compatibility key set.
- Debug-only markdown smoke test hotkey (`Ctrl+Alt+Shift+M`) in MainWindow to validate formatter actions against selected text and surface pass/fail quickly during QA.
- CI quality gate workflow (`.github/workflows/quality-gate.yml`) to enforce Debug/Release builds and relay federation smoke checks on `main` push/PR.
- New `Tests/Zer0Talk.Tests.csproj` xUnit test project with initial message-model regression coverage.
- New UID normalization utility (`Utilities/UidNormalization.cs`) with automated tests for prefix/case normalization.
- New outbox edit lifecycle tests covering dedupe, queued-content update, and cancel removal behavior.
- Origin-to-release promotion playbook (`docs/origin-to-release-promotion.md`) and helper script (`scripts/promote_origin_to_release.ps1`) to selectively cherry-pick validated commits into release.
- Added `scripts/list_promotion_candidates.ps1` to enumerate and copy `[promote]` candidate SHAs before release promotion.
- `scripts/promote_origin_to_release.ps1` now supports interactive candidate selection when `-CommitShas` is omitted.
- Conversation search v1 in chat header with in-thread query, next/previous match navigation, clear action, and active-match indicators.
- Reply workflow v1 with message-level reply action, composer reply chip, inline reply preview chips in timeline, and lightweight reply metadata transport.
- Contact-level notification policy toggles (mute/priority) from contact context menu with persistence in encrypted contacts storage.
- Encrypted backup/restore UX in Settings now exports `.ztbackup` archives with an embedded backup manifest and supports restore/import with overwrite confirmation.
- Message space organization controls in chat: per-message `Pin`/`Star` actions with persistent flags and saved views (`All`, `Unread`, `Mentions/Important`, `Attachments`).
- Multi-device migration bundle flow in Settings: one-time encrypted `.ztmigrate` export with transfer code ceremony and guided restore compatibility.
- Monitoring productization pass: user-facing health score and actionable `Connection Doctor` guidance in Monitoring window.
- Trust ceremony profile UX: contact fingerprint display, `Verified On` timestamp, and recent verification history entries.
- Re-verify flow in contact profile so users can perform a fresh ceremony without clearing prior trust state.
- Unicode emoji catalog resource (`Resources/Data/emoji-test.txt`) with loader/model utilities for category-driven reaction picker population.
- App-wide flag graphics resource pack (`Assets/Flags/*.png`, 246 embedded country/region flags) with manifest index (`Resources/Data/flags-index.json`) for reusable lookup.
- Message composer emoji picker integration as a shadowed glyph button with category-based emoji selection for inserting emojis into messages.
- EmojiOnlyFontSizeConverter utility for conditional emoji sizing (72pt for emoji-only messages, 16pt for mixed content).

### Updated
- Contacts list theming was centralized into sovereignty styles so hover/selected/focus visuals now follow theme resources consistently across all built-in themes.
- Theme save/export pipeline now auto-backfills required list/contact compatibility color keys (`App.ItemHover`, `App.ItemSelected`, `App.AccentLight`, border/list brush sync keys).
- Composer markdown row now includes an icon-only Fluent toggle to hide/show formatting buttons with tooltip guidance.
- AppServices critical outbox/remote-message guard paths now emit structured warning logs on failures instead of silently swallowing exceptions.
- Quality gate now runs automated tests and includes a PR guard that blocks newly introduced bare `catch { }` blocks in `App`/`Services`/`ViewModels` critical paths.
- Quality gate now uploads CI diagnostics artifacts (`.trx` test results and federation smoke log) for faster failure triage in GitHub Actions.
- Contact context menu notification actions are now state-aware (`Mute`/`Unmute`, `Mark as priority`/`Remove priority`) instead of generic toggles.
- Conversation search navigation now auto-scrolls to the active result when stepping through matches.
- Notification inbox ordering now prioritizes VIP and mention-triggered items ahead of standard notices.
- Toast notifications now include quick actions (`Go to Chat`, `Reply`, `Mute 1h`, `Mark read`) for message notifications.
- Incoming notification behavior now supports quiet-hours semantics with priority/mention bypass options.
- Verification dialog now includes side-by-side fingerprint compare guidance before confirming trust.
- Verification semantics were clarified in UI: shield badge indicates identity verification, while lock icon indicates encrypted transport state.
- Message hover reactions now use a compact single add-reaction button with a left-anchored flyout that keeps the action bar narrow.
- Reaction picker now renders grouped emoji categories from the Unicode catalog in a scrollable popup, including the standard Facebook/Twitter-style reaction set.
- Reaction picker now includes inline search to filter emoji/categories quickly in large catalogs.
- Reaction picker now supports category selection and only renders the active category grid (instead of all categories at once) to keep the flyout responsive on large emoji catalogs.
- Reaction picker now includes a skin tone selector for supported human/hand emojis.
- Reaction picker category selector now shows per-category icons for faster visual navigation.
- Reaction picker layout has been enlarged for readability (larger popup, larger controls, and 24px emoji glyphs with bigger hit targets).
- Reaction picker now scales to main-window size (responsive width/height caps) and uses fewer columns with larger cells to avoid off-window overflow and horizontal clipping.
- Reaction picker `Flags` category now renders real embedded colored flag graphics (image buttons) instead of relying on font-based regional indicator rendering.
- Reaction picker received layout tuning: narrower panel/cells to prevent horizontal overflow while searching, and adjusted flyout placement/offset so it opens closer to center instead of hugging the top edge.
- Reaction picker flyout placement is now adaptive by trigger-row position (top/middle/bottom), dynamically choosing top/bottom placement and offsets to better stay in-view and feel centered.
- Reaction picker adaptive placement now applies stronger center bias and explicit right/left edge overflow guards, with extra downward offset for top-row messages.
- Reaction picker positioning now anchors from the chat area left boundary (Discord-style), keeps the flyout clamped inside the main window, and uses steadier offsets across trigger rows.
- Reaction picker horizontal placement was further corrected to deterministic chat-left anchoring with stricter right-edge clamping, preventing overlap/off-window drift on right-side message rows.
- Reaction picker now uses a fixed panel width and a single deterministic chat-left placement lane, eliminating responsive width jitter and random horizontal drift that could push content off-window.
- Reaction picker popup constraints now use slide-only adjustment (no auto flip jitter) with a fixed 420px panel width for consistent Discord-style placement and no horizontal hunt behavior.
- Reaction picker placement was simplified to API-compatible deterministic offsets in a fixed chat-left lane, with auto-flip disabled and minimal top/bottom behavior to reduce jitter.
- Reaction picker implementation switched from per-message `Flyout` to a single shared `Popup` with explicit coordinates, fixed width, and stable chat-lane anchoring to prevent right-drift and random repositioning.
- Shared reaction picker popup now targets the root window coordinate space and uses explicit below-first / above-if-needed placement checks to prevent top-corner jumps and clipped headers.
- Shared reaction picker popup placement now resolves anchor coordinates into the chat canvas (`ChatScroll`) space and clamps width/position to that viewport so it stays over the actual message area.
- Reaction picker dropdown behavior now opens downward from the clicked message reaction button (no upward flip) over the chat canvas area.
- Reaction picker sizing was refined for usability: horizontal sizing was restored to the fixed lane behavior, and vertical sizing now keeps a stable usable dropdown height so the emoji grid does not collapse.
- Reaction picker vertical sizing logic was corrected to avoid open/click regressions: dropdown height is no longer forced to a fixed value and now caps to the available in-canvas space below the clicked reaction button.
- Reaction picker click handling now preserves the target message ID during popup close, fixing a race where clicking an emoji could close the picker without applying the reaction.
- Reaction picker vertical height behavior was stabilized to a consistent usable dropdown size (no aggressive below-space collapse), while preserving downward-open positioning and reaction click handling.
- Message reaction chips now render real flag images for country-flag reactions (with text fallback for non-flag emojis).
- Discovered peers list now renders real country flag graphics from `CountryCode` hints, with globe fallback when unavailable.
- Security settings blocked-IP and blocked-range lists now render real country flag graphics (with country-code fallback only when no flag asset is available).
- Added reusable flag rendering infrastructure for all views: `FlagImageCatalog`, `CountryCodeToFlagBitmapConverter`, and `Controls/FlagImage` to map country codes to real flag bitmaps.
- Reaction picker entries now expose tooltips with human-readable emoji names and country flag names/codes, and `Flags` search now matches country names (not just two-letter codes).
- Send button removed from chat composer in favor of implicit send-on-Enter/Shift+Enter behavior with emoji picker integration.
- Emoji-only messages now render at 72pt font size (increased from default 16pt) in both the markdown viewer and fallback text renderer for improved visibility.
- Message composer maximum height increased from 120px to 160px to better accommodate emoji input and multi-line composition.
- Reverify button in contact profile now appears when either `IsVerified` or `PublicKeyVerified` is true, enabling re-verification when contact keys change or verification needs renewal.
- Emoji catalog loader now loads only fully-qualified Unicode emoji variants (ignoring minimally-qualified duplicates) to eliminate redundant entries in picker categories.
- Relay connected-client operator view now defaults to privacy-safe handle-centric records, with optional sensitive fields controlled by relay config.
- Relay Console live log behavior now matches Probe Audit behavior with follow-latest state, unseen-entry tracking, and contextual Jump-to-latest tooltip text.
- Relay queue diagnostics now include first-arrival moderation handle, relay role, and repeated-first-arrival streak warnings to make pending-session root cause analysis faster.
- Relay Console now translates low-level relay transport messages into operator-friendly plain-English status lines, while Probe Audit retains protocol-level technical detail.


### Fixed
- Custom and imported `.zttheme` files now auto-normalize missing compatibility color overrides at load/register time, preventing fallback Fluent blue bleed in contact/list states.
- Added fallback `App.ItemHover`/`App.ItemSelected` resources in sovereignty base so older themes without explicit keys still render stable contact/list states.
- Composer markdown buttons (Bold/Italic/Underline/Strike/Quote/Code/Spoiler) now preserve highlighted text selection and correctly wrap selected text instead of replacing it with placeholder text.
- Floating markdown selection ribbon actions now apply reliably after selection, with focus/selection handling fixes that prevent no-op clicks.
- Underline markdown now uses `++text++` and renders as true underline (instead of `__text__`, which markdown interprets as bold).
- Underline is now available on the floating markdown toolbar and underline tooltips use the correct `++text++` syntax.
- Composer markdown tools visibility toggle now persists in settings across app restarts.
- Spoiler inline chips now align with surrounding text baseline instead of rendering slightly raised.
- Spoiler rendering now uses run-based inline text with message-level click-to-reveal/hide (instead of inline UI containers) for consistent baseline alignment.
- Spoiler rendering preserves exact spaces around spoiler boundaries in mixed markdown text.
- Unlock flow now shows a persistent warning notice when encrypted settings fail to decrypt and are auto-reset to secure defaults (instead of silent reset behavior).
- Reaction command parameter handling now accepts flyout context objects (not only raw message IDs), preventing binding failures in nested picker templates.
- Reaction picker search state now resets on open/close and the search box is focused on open for faster keyboard-driven picking.
- Missing `OrMultiConverter` resource registration in MainWindow.axaml that caused application startup crashes when accessing contact profile re-verification controls.
- Duplicate emoji entries in composer emoji picker (e.g., "Face in the Clouds" appearing twice) by filtering to fully-qualified Unicode variants only.
- Relay moderation controls now support handle-based operator blocking that immediately purges pending invites, disconnects active relay sessions for the blocked UID, and enforces blocks across directory commands.
- Relay OFFER/diagnostic logging now avoids exposing raw endpoint payloads by default, reducing sensitive operator-surface leakage.
- Relay session pairing now suppresses duplicate same-side arrivals for an already-pending session key (`ERR already-queued`) instead of replacing the waiting pending side, reducing queue churn when one peer repeatedly arrives first.
- Relay pending cleanup now expires unknown/anonymous pending sides faster, and stale pending entries are replaced during pairing attempts so disconnected ghost waiters stop lingering in queue.
- Client relay invite parser now correctly handles batched `INVITES` payloads when session keys contain `:` (for example `uidA:uidB`), preventing dropped invites and missing ACK/join behavior under repeated relay offers.

## [0.0.4.03-Alpha] - 2026-02-28

### Added
- Security replay defense window for inbound signed chat/edit/delete frames (`0xB0`/`0xB1`/`0xB2`) to reject duplicate/replayed message IDs within a bounded TTL.

### Updated
- Link preview fetch pipeline now uses manual redirect handling with per-hop security checks instead of automatic redirect following.
- URL launcher now enforces an explicit `http/https` scheme allowlist before invoking OS handlers.
- Relay candidate selection now accepts saved/seed relays even when `RelayServer` is empty and adds fallback attempts on port `8443` when no explicit port is supplied.
- WAN directory registration now tracks auth tokens per relay endpoint (instead of a single global token) to improve multi-relay stability.

### Fixed
- Security audit remediation: SSRF in link previews was patched by blocking loopback/local/private/link-local/ULA targets (including DNS-resolved destinations) and validating every redirect hop before fetch.
- Security audit remediation: protocol-handler abuse from arbitrary URI launching was patched by rejecting non-`http`/`https` schemes at launch time.
- Security audit remediation: inbound replay acceptance of valid signed frames was patched with peer+frame+message-id dedup tracking and timed eviction.
- Security audit remediation: message-store tamper/corruption fail-open behavior was patched by quarantining unreadable conversation files and emitting explicit diagnostics.
- Security audit remediation: sensitive plaintext logging exposure was reduced by removing raw chat content logging and replacing it with metadata-only entries.
- Security audit remediation: update trust hardening was patched with trusted HTTPS host checks for manifest/installer sources and Authenticode verification before installer execution.
- Security audit remediation: remembered passphrase storage was hardened by adding DPAPI optional entropy, zeroing sensitive buffers, and migrating away from duplicate protected-blob storage in settings.
- Security audit remediation: passphrase export save flow on Windows now writes DPAPI-protected output by default instead of raw plaintext.
- Relay reliability remediation: relay fallback is no longer blocked by empty `RelayServer` when valid saved/seed endpoints exist.
- Relay reliability remediation: pending relay timeout defaults were raised to `60s` and migrated on load to align with client pair-wait windows.
- Relay reliability remediation: active sessions are no longer evicted by an aggressive 2-second age heuristic; only dead TCP sessions are replaced.
- Relay reliability remediation: unauthorized `POLL/WAITPOLL` no longer auto-register directory entries with port `0`; clients are required to re-register.
- Relay reliability remediation: relay host now applies an authenticated per-UID command limiter to reduce CGNAT false positives from IP-only throttling.

## [0.0.4.02-Alpha] - 2026-02-27

### Added
- Client auto-update system with manifest-first release discovery and GitHub release API fallback.
- Auto-update release automation workflow for build, packaging, manifest generation, and release upload.
- `Settings > General` toggle: `Allow Auto Updates`.
- `Settings > General` action: `Check for Updates Now` (manual check path).
- Update status display in Settings: `Last checked` timestamp.

### Updated
- Release pipeline updated to publish directly from `AnotherLaughingMan/Zer0Talk-Releases` using built-in workflow token.
- Installer/release flow aligned with updater requirements (`update-manifest.json` + installer + release archives).
- Version and build labeling aligned for `0.0.4.03-Alpha` across app/relay display surfaces.

### Fixed
- CI release build failures caused by missing ignored source files required for compile.
- Manual workflow dispatch tag resolution (avoids invalid branch-as-tag behavior).
- Auto-update controls now allow users to disable background checks while retaining explicit manual checks.
