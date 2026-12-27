# AGENTS.md — PhoneNumbers.Demo.E2E

Playwright browser tests (C#, xUnit) for the Blazor demo. They drive the **published, trimmed
WebAssembly build**, served by an in-process stand-in for GitHub Pages (`Infrastructure/PagesHost.cs`):
files under `/libphonenumber-csharp/` only, `/x` served from `x.html`, and any other path answered 404
with `404.html`. Not in `PhoneNumbers.slnx`, so the main test run needs no browser.

## The rule: browser-only failures, nothing else

**A test belongs here only if it would fail for a reason the bUnit suite
(`PhoneNumbers.Demo.Tests`) cannot see:**

- the trimmed WebAssembly runtime: library code or embedded data the trimmer strips
- the deployment wiring: `<base href>` / `PathBase`, the HTML file, title and canonical
  URL published for each route, `sitemap.xml`, `/parse.html` opening `/parse`, the `404.html`
  fallback, fingerprinted assets
- the `window.phoneDemo` JavaScript in `wwwroot/index.html`, and the pre-paint theme script
- real browser behaviour: focus, clipboard, storage across a reload, the viewport-driven layout
- an axe accessibility audit

Everything else (branches, edge inputs, error messages, empty states) goes in bUnit, and number
edge cases go in the library's own tests. One flow per feature here, not one test per case.

**Budget: about 15 test methods and under 3 minutes in CI.** The CI job's 15-minute timeout is the
hard stop. Adding past the budget needs a reason in the PR description.

## Writing a test

- Join the shared collection, `[Collection(SiteCollection.Name)]`, and take `SiteFixture` in the
  constructor. Open a session per test with `await using var session = await site.OpenAsync(...)`:
  a fresh browser context with locale, time zone, reduced motion, colour scheme and viewport pinned,
  Google Fonts answered locally, and a Playwright trace recorded.
- `session.GoToAsync(route)` navigates (routes are relative to the site root, e.g. `"parse?n=…"`)
  and waits for the page's `<h1>` inside the app's own `<main id="app-content">`. The loading screen
  in `index.html` has a `<main>` and an `<h1>` as well, so a locator for either must go through
  `Layout.Main` or `Layout.Heading`, never through the role alone.
- Locate by role, label or accessible name through the page classes in `Pages/`, never by CSS
  class. A new control a test drives gets a locator there.
- Assert with Playwright's auto-waiting `Expect(...)`. **No fixed waits**: `Task.Delay`,
  `Thread.Sleep`, `WaitForTimeoutAsync` and the non-waiting `IsVisibleAsync`/`IsHiddenAsync` are
  banned in `BannedSymbols.txt` and fail the build (RS0030). No retries either: a flaky test is a
  bug, fixed at its cause.
- Compute expected values from the library (`PhoneNumberUtil.GetInstance()`, `GetExampleNumber`,
  `Format`), so a metadata sync never breaks a test.
- End with `session.AssertNoProblems()`. It fails on console errors, uncaught exceptions, failed
  requests, error statuses and any request to a host other than the site's own and Google Fonts.
- Test names are snake_case behaviour sentences, as in `PhoneNumbers.Demo.Tests`.
- Smoke tests carry `[Trait("Category", "Smoke")]`. Only those run against the live site after a
  deploy, so they must not depend on anything only the local host provides.
- Accessibility: a violation is fixed in the demo. A rule is disabled only for a confirmed axe
  false positive, with a comment saying why. There is no baseline file.

## Run

```bash
pwsh csharp/PhoneNumbers.Demo.E2E/bin/Debug/net10.0/playwright.ps1 install chromium   # once, after a build
dotnet test csharp/PhoneNumbers.Demo.E2E                                               # must report ~30 tests, never 0
```

Locally the fixture publishes the demo itself (Release, `PathBase=/libphonenumber-csharp/`) into
`artifacts/demo-e2e/site/`, which takes a minute. Point `DEMO_SITE_DIR` at an existing publish
output to skip that, or `DEMO_BASE_URL` at a deployed site to test it instead of a local one.
Never pass `-p:TargetFrameworks=…`: the project sets `TargetFramework` (singular), and overriding
the plural drops the xunit runner and runs zero tests.

A failed test's trace is written to `artifacts/demo-e2e/traces/` (CI uploads the folder when the job
fails). A test that reaches `AssertNoProblems()` cleanly discards its trace, so every test ends with it.
Open one with:

```bash
pwsh csharp/PhoneNumbers.Demo.E2E/bin/Debug/net10.0/playwright.ps1 show-trace artifacts/demo-e2e/traces/<test>.zip
```
