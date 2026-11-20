Model-only verification harness, designed for Linux .NET 10 CI. It must never run against production data. From the project root, create /tmp/xpos-sales-tests and run:

`XDG_DATA_HOME=/tmp/xpos-sales-tests dotnet run --project Verification/SalesManagement.Tests.csproj`

The test runner rejects a data directory outside that isolated path. Source files use .cs.txt so the WPF project does not compile them. The verification project sends generated build files to /tmp, outside the application source. It does not exercise WPF controls or a printer.
