# tik4net.connectionbuilder

A desktop app (Avalonia, Windows / Linux / macOS) that composes a tik4net connection string by clicking: the transport,
the router, the login, an optional RoMON agent and the advanced options. The string is rewritten as the form changes,
and a string pasted into it fills the form.

- Only the options the chosen transport uses are shown and written (`TikConnectionStringBuilder.AppliesTo`).
- The password can be the password itself, `env:NAME`, `file:PATH`, or — on Windows — `dpapi:` encrypted for this
  account or this machine (`TikPassword.ProtectWithDpapi`).
- The output can be copied as the string, an `appsettings.json` entry, an `App.config` entry, or C#.

Everything it knows about keys and value forms comes from `TikConnectionStringBuilder` in the library; the app holds
none of its own. The view models are tested without a window in `tik4net.unittests/ConnectionBuilder/`.

```bash
dotnet run --project Tools/tik4net.connectionbuilder
```
