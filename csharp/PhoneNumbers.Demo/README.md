# libphonenumber-csharp Demo

A Blazor WebAssembly demo site that runs the [libphonenumber-csharp](https://github.com/twcclegg/libphonenumber-csharp) library entirely in the browser. No server-side code — everything executes client-side via WebAssembly.

Deployed to GitHub Pages via the [`deploy-demo.yml`](../../.github/workflows/deploy-demo.yml) workflow.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`global.json` pins `10.0.100` or a later 10.0 feature band)

Verify your installation:

```bash
dotnet --version
# Should print 10.0.x
```

## Running Locally

From the repo root:

```bash
dotnet run --project csharp/PhoneNumbers.Demo
```

Then open `http://localhost:5000` in your browser. The first load downloads the WebAssembly runtime and metadata (~5–10 MB); subsequent loads are cached.

The dev server supports hot reload — most Razor changes reflect without a full restart.

## Building for Production

```bash
dotnet publish csharp/PhoneNumbers.Demo -c Release -o out/demo
```

The published static files land in `out/demo/wwwroot/`. Serve that directory from any static host (GitHub Pages, Netlify, Azure Static Web Apps, etc.).

### GitHub Pages path prefix

GitHub Pages project sites are served from `/<repo-name>/`, not `/`. Before deploying, patch the `<base href>` in `index.html` and copy it to `404.html` for SPA routing:

```bash
REPO=libphonenumber-csharp
sed -i "s|<base href=\"/\" />|<base href=\"/${REPO}/\" />|g" out/demo/wwwroot/index.html
cp out/demo/wwwroot/index.html out/demo/wwwroot/404.html
touch out/demo/wwwroot/.nojekyll
```

The [`deploy-demo.yml`](../../.github/workflows/deploy-demo.yml) workflow does this automatically on every push to `main` and on a weekly schedule.

## Project Structure

```
PhoneNumbers.Demo/
├── Components/
│   ├── Icons/                  # One Razor component per SVG icon (<SearchIcon />, …)
│   ├── ApiReferenceLink.razor  # Page eyebrow linking to the API reference
│   ├── CodeSample.razor        # "The C# for this" block on every feature page
│   ├── CopyButton.razor        # Copy to clipboard, with a confirmation
│   └── RegionSelect.razor      # Region dropdown, by country name
├── Layout/
│   └── MainLayout.razor        # Sidebar + responsive shell
├── Pages/
│   ├── Home.razor              # Hero, quick demo, feature cards
│   ├── ParseValidate.razor     # Parse, validate, inspect properties
│   ├── Formatting.razor        # All format types + out-of-country
│   ├── LiveFormatter.razor     # As-you-type formatter
│   ├── FindNumbers.razor       # Extract numbers from free text
│   ├── GeoTimezone.razor       # Geocoding, timezone, carrier lookup
│   └── ShortNumbers.razor      # Emergency numbers and short codes
├── wwwroot/
│   ├── css/                    # One file per component; app.css holds the design tokens
│   └── index.html
├── App.razor
├── CodeSnippets.cs             # The C# the CodeSample blocks show
├── RegionNames.cs              # Country names for region codes
├── _Imports.razor
├── Program.cs
└── PhoneNumbers.Demo.csproj
```

## Notes

- The project references `PhoneNumbers.csproj` directly (via `ProjectReference`) rather than the NuGet package, so any local changes to the library are immediately reflected in the demo without a publish step.
- The library embeds all phone number metadata as binary resources at build time; there are no runtime XML or zip files to deploy alongside the WASM output.
- Warnings are errors here too: `<TreatWarningsAsErrors>` comes from `csharp/Directory.Build.props`, so a Razor warning fails the demo build.
