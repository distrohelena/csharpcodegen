# Portable ordinal case data

`cs2.cpp/.net.cpp/runtime/native_ordinal_case.hpp` pins scalar simple-uppercase mappings accepted by CLR `StringComparison.OrdinalIgnoreCase`. The generator enumerates all Unicode scalars with `Rune.ToUpperInvariant`, excludes mappings not equivalent under ordinal comparison (for example dotless i and long s), verifies UTF-16 width, and compresses ordered equal-delta runs. Isolated surrogates remain unchanged. This is ordinal casing, without culture-sensitive collation or full case-fold expansions.

Reproduce from a directory outside any SDK9 global.json, using installed .NET SDK 10.0.401 / runtime 10.0.12 and the invariant sort version recorded in the header. For this checkout:

```powershell
dotnet run --project C:\dev\helworks\helengine\engine\vendor\csharpcodegen\tests\ordinal-case-table\OrdinalCaseTable.csproj --artifacts-path C:\temp\cozy-helengine\ordinal-case-artifacts -- C:\dev\helworks\helengine\engine\vendor\csharpcodegen\cs2.cpp\.net.cpp\runtime\native_ordinal_case.hpp
```

The header records the oracle runtime, globalization sort-data version, counts, and SHA256 of all canonical scalar mappings. A different runtime/globalization data version can change mappings: review that difference as a data upgrade. Runtime consumers have no dependency on the generator, host locale, ICU, or an operating-system casing API. The native compatibility regression compares generated search/ordering and every scalar mapping against the running CLR independently of range compression.
