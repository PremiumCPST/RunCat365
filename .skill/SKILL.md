---
name: maintain-runcat365
description: Develop, test or resume work on the PremiumCPST RunCat365 C# fork. Use for changes to the Windows tray app, runners, settings, localization or fork releases.
---

# Maintain the RunCat365 fork

- Fork: https://github.com/PremiumCPST/RunCat365. Upstream: https://github.com/runcat-dev/RunCat365 (Takuto Nakamura / Studio Kyome). Work on a feature branch; don't write to upstream or force-push. Check the current branch and uncommitted work first.
- Keep Windows notification-area behavior: left click opens or reactivates RunCat, right click opens the quick menu, closing a window leaves the icon running, and Quit ends the app. Don't remove WinForms code while the icon, menu or secondary windows still use it.
- Start in `Program.cs` for settings and animation timing; `ContextMenuManager.cs` owns the tray icon and menu; `Runner.cs` and `resources/runners/` define built-in runners. These paths are under `RunCat365/`. The default runner is Cat. New frames must be legible at actual notification-area size. Reuse the existing collectors, actions and settings instead of building duplicates.

## Build and verify

On Windows, with the .NET SDK and the Windows targeting tools used by the project:

```powershell
dotnet build .\RunCat365\RunCat365.csproj -c Release -p:Platform=x64
```

This command was exercised on Windows for the WinForms baseline and local tray/FPS changes. For a WinUI prototype or if the project structure changes, read the current project file and build instructions before claiming that variant compiles.

Test the real entry point on Windows. Check both mouse clicks, keyboard focus, close/reopen and Quit, light and dark themes, display scaling, animation and saved settings. A successful build or image simulation is not a tray test. Say exactly what you ran and which checks remain.

## Localization

For a new label, update English `Properties/Strings.resx` and every supported `Strings.*.resx` under the project, plus the strongly typed getter if used. For an entirely new locale, match the Spanish resource structure, translate values rather than keys or comments, and preserve the full key set. Register the culture, font and full-width rules in `SupportedLanguage.cs`, keeping entries in alphabetical order, and update the README language list. Build and verify with the target Windows language.

## Review and releases

Keep each branch focused. Use the existing `.github/pull_request_template.md` and the contribution rules for a PR. Review the branch diff from its base, use a concise English title and body, and tick only checks you actually ran. Prepare a draft rather than opening a PR where authorization is unclear.

For the fork, keep test tags under `fork/v0.x.y-alpha.n` or `fork/v0.x.y-beta.n`. Tag the verified commit and state what changed, what passed on Windows and what remains unverified. Do not overwrite an existing tag. Remove superseded work branches only when their commits are retained and branch cleanup is authorized. Keep sensitive data or personal machine paths out of the repository.
