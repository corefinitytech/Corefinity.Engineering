# Corefinity.Revit.Addin

Revit integration boundary (M6). See `docs/REVIT_INTEGRATION.md` for what it does and how to install and test it.

- Built through `Corefinity.Revit.sln`, never through `Corefinity.Engineering.sln`.
- References `RevitAPI.dll` and `RevitAPIUI.dll` from `$(RevitApiPath)` with `Private=false`.
- Fails fast with error `CFREVIT001` when the assemblies are not present. There are no stubs or fakes.
- May reference `Corefinity.Contracts` only. Never the desktop application, WPF shell or Infrastructure.
- Folders: `Application` (entry point), `Commands` (ribbon), `ExternalEvents`, `Communication` (exchange folder),
  `ModelReading`, `Operations`, `Logging`, `Manifest`.
