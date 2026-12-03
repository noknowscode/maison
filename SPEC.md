# Hearth: Uno Platform Android app, build spec

The health rules (domains, weights, caps, bands, what onboarding creates) live in the doc **Hearth: health model spec** (https://claude.ai/artifact/5VVZTaLj8BqLxr84rPczj3). This file covers how the Uno app carries them out. Where the two disagree, the doc wins for rules and this file wins for app structure.

Deviations from the doc, decided while building:
- Smoke and CO alarm test is seeded for every home, condos and renters included (every home has alarms).
- Renters get no exterior or structural care (chimney, gutters, roof, tap); their interior care stays (alarms, heating filter).
- A municipal set-aside you haven't stated is not scored. Hearth asks for the amount.
- Next is picked by fixing each item in turn and rolling up again, so caps count. The doc's gain formula is the uncapped case.
- Only an item scoring under 90 can be Next (due within a week, overdue or behind); otherwise Home says "Nothing needs you today."

## Architecture Brief

**Targets.** `net10.0-android` (Pixel 8) and `net10.0-desktop` (used for running and screenshots during the build). Uno.Sdk **7.0.22**, pinned in `global.json`. .NET 10.

**UnoFeatures.** SimpleTheme, Hosting, Toolkit, Logging, Mvvm, Configuration, Navigation, ThemeService, Skia.

**Presentation: MVVM.**
- Decision: CommunityToolkit.Mvvm view models with `x:Bind`. The template's MVUX is dropped.
- Reason: all state is one in-memory `HearthState`, changed by pure, synchronous functions in Hearth.Core. Pages are projections of that state plus UI toggles (step, focused domain, open form). There are no async feeds for FeedView to manage. The one async step, the simulated Hydro connection, is a single delay.
- Tradeoff: no FeedView states for free. The connect step's loading and error states are written by hand.

**Projects.**
- `Hearth.Core` (net10.0, no UI dependencies)
  - `Iso/`: the home builder, ported from `kit/builder.js`. It is proven path-for-path against the JS (146 renders, 67,231 paths). It adds the meter, survey stake and ladder, and named marks for beacons.
  - `Health/`: model records, `Scoring`, `Seed`, `Actions`, `Simulate`.
- `Hearth.Core.Tests` (xUnit): the golden builder test and one test per health rule and per test home.
- `Hearth` (Uno single project): pages, view models, `IslandView`, `HearthStore`.

**Shell and routes.**
- Frame navigation, as the template's `InitializeNavigationAsync` sets up.
- Start route: `Home` when a saved home exists, else `Onboarding`. The choice is made in `initialNavigate`.

**Services (DI).**
- `HearthStore` (singleton):
  - holds `HearthState` and raises `Changed`;
  - writes JSON to `ApplicationData.Current.LocalFolder/hearth.json`;
  - source-generated `JsonSerializerContext`, so trimming is safe.
- `IClock` (singleton): today's date. Exists so tests can pin a date.

**Models.**
- `OnboardingViewModel`: step, draft `Home` and name. `Finish()` seeds through `Seed.Apply`, saves, and moves to the reveal. `Open()` navigates to `Home` and clears the back stack.
- `HomeViewModel`:
  - reads the store and recomputes `Scoring.Evaluate` on every change;
  - exposes the headline, Home bar segments, Next card, beacons, the focused domain sheet (rows, metric, counts chip) and the open form;
  - every action calls one `Actions.*` function, then the store.

**Platform constraints.**
- `SKCanvasElement` (Skia renderer) draws the island on Android and desktop.
- Element and ancestor `Opacity` don't reach the canvas, so alpha is baked into paints.
- Android back: when a sheet or form is open, back closes it (subscribed only while open).

**Testing.** `dotnet test` for Core. Desktop runs under Xvfb with screenshots of six profiles: house with pool, condo, renter, plex, house without chimney, solar home. The App MCP isn't available in this workspace (see Unresolved Questions).

**Capability inventory.**

| Capability | Status | Choice |
|---|---|---|
| Isometric home, turnable | implemented | C# port of builder.js on SKCanvasElement |
| Beacons on real parts | implemented | builder marks, projected per frame |
| Front photo becomes the home | substituted | photo picker + a fixed "read" sample, labelled editable (no vision model) |
| Connect Hydro-Québec | substituted | simulated 30 days of use, labelled simulated |
| Persistence | implemented | JSON in LocalFolder |
| Day/night theme | implemented | ThemeService + night material palette derived from day |
| Notifications / reminders | omitted | not in scope for the prototype |

## Design Brief

- **Visual direction.** Soft Materialism, as in the canvas prototype:
  - warm paper background (#F5F0EC day, #1B1A19 night);
  - ink #1F1F1E; one wash colour per domain;
  - the island is the only rich object, and everything else is type and hairlines.
- **Tokens** (App.xaml, ThemeDictionaries Light/Dark):
  - `PaperBrush`, `CardBrush`, `InkBrush`, `MutedBrush`, `HairBrush`, `TrackBrush`, `OnInkBrush`;
  - `Wash{Power,Bills,Taxes,Care,Projects}Brush` and `Glow*Brush` per domain.
  - Corner radii: 14 cards, 22 sheet, 12 buttons. Spacing on 4/8/13/21.
- **Type ramp** (styles in `Styles/Type.xaml`):
  - `Brand`: Newsreader Light Italic 22;
  - `Lede`: Newsreader Light 26;
  - `Title`: Newsreader Light 30;
  - `Body`: Newsreader 17;
  - `Kicker`: Martian Mono 10, caps, spaced;
  - `Data`: Martian Mono Medium 13;
  - `Small`: Martian Mono 11.
- **Fonts.** Static TTFs in `Assets/Fonts` with underscore names, referenced as `ms-appx:///Assets/Fonts/<file>#<family>`:
  - Newsreader Light, Light Italic and Regular;
  - Martian Mono Regular and Medium.
  - Newsreader has no arrow glyph, so arrows are set in Martian Mono.
- **Layout.**
  - A phone column, max 480 wide, centred on desktop. Single column; no breakpoints are needed beyond centring.
  - Safe-area insets on Android through `utu:SafeArea`.

## Interaction Brief

- **Flows.**
  - First launch: Onboarding (welcome → type → shape → finish → yard → living there → name) → reveal → Home.
  - From Home: Edit home → Onboarding (choices kept) → Save → re-seed → Home, with a one-line summary of what was added or removed.
- **Input.**
  - Drag the island: across turns it (0.5°/px), down tilts it (0.3°/px, 12–60°). Arrow keys on desktop.
  - Tap a beacon to focus its domain. Tap a Home bar segment to do the same.
- **States.**
  - A domain with no measurable items shows its reason in place of a score.
  - Connecting power shows "Reading 30 days of use" for 1.4 s, then data, with a Retry path for failure.
  - A meter reading lower than the last one is refused with a message.
- **Motion.**
  - The turn follows the finger with an exponential follow (τ 90 ms).
  - Focus zoom eases over 420 ms with `cubic-bezier(.32,.72,0,1)`.
  - Under reduced motion, both settle at once.
- **Accessibility.**
  - Every button has an `AutomationProperties.Name`.
  - Beacons are listed as buttons in the Home bar as well, so the island isn't the only path.
  - Score states carry words ("Overdue", "Paid"), not colour alone.
- **Runtime verification.** For each of the six profiles:
  - the items match `SeedTests`;
  - beacons sit on drawn parts;
  - the Home number matches `Scoring.Evaluate`.

## Spec Graph Brief

```text
Shell (Frame)
├─ Onboarding   ViewMap<OnboardingPage, OnboardingViewModel>   start when no saved home
│  └─ Open → -/Home (clears stack)
└─ Home         ViewMap<HomePage, HomeViewModel>               start when a home is saved
   └─ Edit home → Onboarding (edit mode) → Save → -
```

```text
HomePage
├─ Header: Brand · Date · ThemeToggle ⇒ ThemeService · EditHome → Onboarding
├─ Lede: Kicker "Home health" · Headline ← Score.Headline
├─ HomeBar ← Segments (share, score, domain) → Focus(domain)
├─ IslandView ← Home.Look, Az/El, Beacons, Focus ⇒ BeaconTapped → Focus(domain)
├─ NextCard ← Next (domain, name, status, action) ⇒ DoNext
└─ Sheet (visible when Focus) ← DomainSheet
   ├─ Title, score, CategoryBar ← items by share, CountsChip ⇒ CycleCounts
   ├─ Metric ← domain summary · Say ← domain line
   ├─ Rows ← Row(name, status, counts, action) ⇒ RowAction / Edit
   └─ Form (visible when editing) ← Draft ⇒ Save / Delete / Cancel
```

```text
HearthStore (singleton) ──Changed──▶ HomeViewModel.Refresh ──▶ Scoring.Evaluate(state, today) ──▶ bound properties
OnboardingViewModel ⇒ HearthStore.Save(Seed.Apply(home, items))
Row actions ⇒ Actions.* ⇒ HearthStore.Save
```

```text
App.xaml @App: Paper/Card/Ink/Muted/Hair/Track/OnInk (ThemeResource) · Wash*/Glow* (ThemeResource)
Styles/Type.xaml @App: Brand, Lede, Title, Body, Kicker, Data, Small (StaticResource fonts)
Status roles carry words: overdue says "overdue", paid says "paid"; colour is never the only cue.
Motion: Turn τ 90 ms; Focus 420 ms ease(.32,.72,0,1); reduced motion snaps.
```

**Spec gate.**

| Check | Result | Note |
|---|---|---|
| Registration | PASS | two pages, two ViewMaps |
| Single writer | PASS | only HearthStore.Save writes state |
| FeedView states | n/a | MVVM; connect step has hand-written loading/error |
| Color cue | PASS | statuses are words |
| Type assets | PASS | static TTFs, underscore names |
| Targets | PASS | Android + desktop; no platform-only nodes beyond back handling |

## Implementation Plan

1. Core: builder port + golden test (done), health model + seed + tests (done).
2. App shell: features, fonts, tokens, store, DI, routes, start route.
3. IslandView: render, drag to turn, beacons, focus zoom, night palette.
4. Onboarding page with Living there and the reveal.
5. Home page: bars, Next card, domain sheet, rows, forms.
6. Verify: tests, desktop screenshots of six profiles, Android build.

## Quality Gates

| Phase | Gate | Done when |
|---|---|---|
| Every change | build + `dotnet test` | 0 warnings in Core, tests pass |
| UI phases | run desktop under Xvfb, screenshots | key states captured and read |
| Feature complete | completeness pass against this spec | gaps listed in Unresolved Questions |

## Risks

- `SKCanvasElement` input and invalidation on Android: verify drag on the device.
- Render cost on the phone: about 24 ms per frame for the densest house on this VM. If drag stutters on the Pixel 8, cache projected paths and skip re-sorting during small angle changes.

## Unresolved Questions

- Android APK: building it here needs the Android SDK licence accepted on your behalf (asked in chat).
- The App MCP / `uno-verify` loop isn't available in this cloud workspace; runtime checks use desktop screenshots instead.
- Photo-to-home and Hydro-Québec connection are simulated (capability inventory).
- Plex rental income is out of scope.
