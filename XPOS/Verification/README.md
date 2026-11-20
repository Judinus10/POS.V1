# Promotion calculation verification

This cross-platform test harness links the actual model source files from the patch. It uses a WPF Application stub only for the existing operator-name accessor. It does not simulate or test WPF controls.

The harness is intentionally guarded for an isolated Linux/WSL directory. It refuses to run against normal local POS data. With .NET 10 installed, run from the project folder:

```bash
mkdir -p /tmp/xpos-advanced-tests
XDG_DATA_HOME=/tmp/xpos-advanced-tests dotnet run --project Verification/PromotionTests.csproj
XDG_DATA_HOME=/tmp/xpos-advanced-tests dotnet run --project Verification/PromotionTests.csproj --no-build -- restart
```

Expected: 74 main assertions and 2 fresh-process restart assertions. The main run resets only the isolated test store. The two-process usage test launches its own executable and inherits the isolated environment. No external services or network connections are used by the model tests.

The .cs.txt names prevent these test entry points from being included accidentally in the main WPF build. MSBuild explicitly compiles them for this verification project.
