# RuneLingo

- Follow the product scope in [docs/PRODUCT_SPEC.md](docs/PRODUCT_SPEC.md) and keep implementation status in [docs/STATUS.md](docs/STATUS.md).
- Process ordinary text only. Skip protected game values. Do not read game memory, inject input, or send chat on the user's behalf.
- Preserve the original message alongside the translation. Keep chat transient unless the user explicitly enables storage.
- Separate real game results from simulator results. Record the client build and the chat channels checked.
- Run `dotnet run --project tests/RuneLingo.Tests` and `dotnet build companion/RuneLingo.Companion` before delivering changes to Companion.
