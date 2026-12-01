# Contributing

For bugs, include the WoW Forever build number, RuneLingo versions, the affected channel and the steps to reproduce the problem. Use a short example with player names and private chat removed.

The add-on lives in `addon/RuneLingo`. The Windows Companion and translation engine live in `companion`. Run the repository tests before submitting a patch.

```powershell
dotnet run --project tests/RuneLingo.Tests
dotnet build companion/RuneLingo.Companion
```

Label results from the Lua and Windows simulations separately from checks in the live game. See the [security notes](docs/SECURITY.md) for what the project reads and sends.
