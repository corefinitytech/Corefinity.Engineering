# Corefinity.Revit.Addin

Revit integration boundary. It contains no code yet: the add-in skeleton is Milestone 6 and will only be
written against verified Revit API references.

- Built through `Corefinity.Revit.sln`, never through `Corefinity.Engineering.sln`.
- References `RevitAPI.dll` and `RevitAPIUI.dll` from `$(RevitApiPath)` with `Private=false`.
- Fails fast with error `CFREVIT001` when the assemblies are not present. There are no stubs or fakes.
- May reference `Corefinity.Contracts` only. Never the desktop application, WPF shell or Infrastructure.

See `docs/REVIT_INTEGRATION.md`.
