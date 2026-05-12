# AI Status Monitor — Build instructions

## Prerequisites

- **Windows 10 / 11 x64** (the project targets `net10.0-windows`).
- **.NET 10 SDK** — install via winget:

  ```cmd
  winget install -e --id Microsoft.DotNet.SDK.10
  ```

  Verify: `dotnet --list-sdks` should include `10.0.x [C:\Program Files\dotnet\sdk]`.

That's it. No Visual Studio required (though it works fine). No CGO toolchain (this isn't the Go variant). No npm.

## Single self-contained `.exe` (the shipped release)

From the `src\<version>\` folder:

```cmd
build-release.bat
```

That script runs:

```cmd
dotnet publish AiMonitor\AiMonitor.csproj ^
  -c Release ^
  -r win-x64 ^
  --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none ^
  -p:DebugSymbols=false ^
  -o AiMonitor\publish
```

Output: `AiMonitor\publish\AIStatusMonitor.exe` — ~72 MB, no external dependencies, runs on any Windows 10/11 x64 machine. Copy it to `release\<version>\` when satisfied.

### What's bundled inside

- Application code (AiMonitor.dll)
- The complete .NET 10 runtime (`coreclr.dll`, `clrjit.dll`, `System.Private.CoreLib.dll`, …)
- WPF native libraries (`PresentationCore.dll`, `wpfgfx_cor3.dll`, `D3DCompiler_47_cor3.dll`, …)
- All NuGet dependencies (CommunityToolkit.Mvvm, Hardcodet.NotifyIcon.Wpf)
- Application icon, 3389 logo, theme tokens, all XAML compiled to BAML

### What `dotnet publish` does on first run

The native libraries get extracted to `%LOCALAPPDATA%\Temp\.net\AIStatusMonitor\<hash>\` once per binary signature, then reused on subsequent launches. This is normal .NET single-file behaviour.

If a user's machine refuses to extract (rare — usually antivirus or AppLocker), use the portable folder ZIP instead (see below).

## Portable folder ZIP (alternative — no self-extraction needed)

If the single-file build has issues on a particular machine, the portable folder bypass is identical to having every dependency physically present on disk:

```cmd
publish-portable.bat
```

That script runs:

```cmd
dotnet publish AiMonitor\AiMonitor.csproj ^
  -c Release ^
  -r win-x64 ^
  -p:PublishSingleFile=false ^
  -p:SelfContained=true ^
  -p:DebugType=none ^
  -p:DebugSymbols=false ^
  -o AIStatusMonitor-portable

powershell -NoProfile -Command "Compress-Archive -Path 'AIStatusMonitor-portable\*' ^
  -DestinationPath 'AIStatusMonitor-portable.zip' ^
  -CompressionLevel Optimal -Force"
```

Output: `AIStatusMonitor-portable.zip` — ~70 MB, contains 266 files. End user extracts the ZIP into a folder and runs `AIStatusMonitor.exe` from inside. Nothing extracts at runtime, so this variant is immune to MOTW / AV / AppLocker issues.

## Iterating to a new version

Same pattern as the sibling NetLens project:

1. Copy `src\<x.y.z>\` to `src\<x.y.z+1>\`:

   ```cmd
   xcopy src\1.0.0 src\1.1.0 /E /I /Y
   ```

2. Bump `<VersionPrefix>` in `src\1.1.0\AiMonitor\AiMonitor.csproj`.
3. Make your changes inside `src\1.1.0\`.
4. Build: `cd src\1.1.0 && build-release.bat`.
5. Copy the resulting `.exe` to `release\1.1.0\`:

   ```cmd
   xcopy src\1.1.0\AiMonitor\publish\AIStatusMonitor.exe release\1.1.0\ /Y
   ```

6. Add an entry at the top of `CHANGELOG.md`.

The old `src\<x.y.z>\` and `release\<x.y.z>\` stay frozen as reproducible snapshots.

## Smoke test after build

The fastest way to verify a fresh build:

```cmd
start /B release\<version>\AIStatusMonitor.exe
timeout 10
curl -s http://127.0.0.1:12100/api/health
taskkill /F /IM AIStatusMonitor.exe
```

You should see `{ "ok": true, "time": "…" }`. If yes, the build is healthy.

For a deeper smoke test that exercises every parser:

```cmd
curl -s -H "Authorization: Bearer <token-from-API-Config>" ^
     http://127.0.0.1:12100/api/diagnostics
```

That returns a per-provider summary of imported incident counts, latest/earliest timestamps and fetch errors — useful for spotting regressions when a provider changes their endpoint.

## Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| `dotnet publish` says "Self-contained must be set" or output is 700 KB | csproj `<SelfContained>` flag conflict with a manual `--self-contained false` CLI argument | Use the unmodified `build-release.bat`; if invoking by hand, prefer `-p:SelfContained=true` over `--self-contained true` (the dash-p form is honoured consistently). |
| Build fails with `MC1005: Invalid AssemblyVersion` | Version part > 65535 | Each of the 4 version parts must fit in UInt16. Use a clean `1.0.0` style. |
| App launches but shows "You must install or update .NET" | Build accidentally produced a framework-dependent apphost | The csproj `<SelfContained>true</SelfContained>` default should prevent this. If it happens, run `dotnet publish` with `-p:SelfContained=true` explicitly. Ship the portable folder ZIP as a fallback. |
| Mistral / Hugging Face show "Insufficient history" forever | These providers no longer publish a machine-readable status feed | Not a build issue — see `docs/PROVIDERS.md`. |
| DeepSeek shows fetch error / TLS reset | Windows SChannel can't talk to the Beijing-hosted custom domain | Already fixed in v1.0.0+ by using `deepseek.statuspage.io`. If you see this, check that `ProviderRegistry.cs` still has the `.statuspage.io` URL for DeepSeek. |
