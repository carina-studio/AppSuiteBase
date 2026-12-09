# SyntaxHighlighting — Architecture

## Purpose

Provides syntax-highlighted text controls and a token-based rendering pipeline for use in AppSuite applications. Depends on `Fonts` (which transitively pulls in `Core`).

## Highlighting Engine (`Controls/Highlighting/`)

- **`SyntaxHighlighter`** — `AvaloniaObject`-based engine. Owns the text formatting pipeline via Avalonia's `TextFormatting` APIs. Key properties: `DefinitionSet`, `Background`, `Foreground`, `FontFamily`, `FontSize`, font weight/style/stretch, `IsMaxTokenCountReached`.
- **`SyntaxHighlightingDefinitionSet`** / **`SyntaxHighlightingDefinition`** — language definition schemas loaded at runtime.
- **`SyntaxHighlightingToken`** — individual token (type, position, styling).
- **`SyntaxHighlightingSpan`** — text span with associated highlighting rules.
- **`RegexSyntaxHighlighting`** — regex-based pattern matcher that produces tokens.

## Text Box Controls

Specialty input controls with live syntax highlighting:

| Class | Purpose |
|---|---|
| `SyntaxHighlightingTextBox` | Base highlighted text box |
| `SyntaxHighlightingObjectTextBox` | Object/serialized data |
| `SyntaxHighlightingValueTextBox` | Structured values |
| `RegexTextBox` | Regex pattern editor with live validation |
| `StringInterpolationFormatTextBox` | String interpolation format |
| `DateTimeFormatTextBox` | Datetime format specification |
| `TimeSpanFormatTextBox` | Timespan format specification |

## Display Controls

- **`SyntaxHighlightingTextBlock`** — read-only highlighted text display.
- **`SelectableSyntaxHighlightingTextBlock`** — user-selectable highlighted text.

## Turning Highlighting Off

`SyntaxHighlightingTextBlock` and `SyntaxHighlightingTextBox` have a styled `IsSyntaxHighlightingEnabled` property (default `true`). While it is `false` the text is shown without highlighting but `DefinitionSet` keeps its value, so a binding to it is never disturbed: the text block falls back to the plain `TextBlock` layout, and the text box passes `null` to its `SyntaxHighlightingTextPresenter` instead of the definition set. It is a styled property because `DefinitionSet` is a direct property, which a style with an activator cannot set. `SelectableSyntaxHighlightingTextBlock` does not have it.

**Selected rows.** Highlighting colours are designed for the normal background, not for the accent fill with white text of a selected `ListBoxItem`, `TreeViewItem` or `ComboBoxItem` (see *Theming: Selection* in `Core/AGENTS.md`). `Themes/Base.axaml` therefore turns highlighting off for a `SyntaxHighlightingTextBlock` whose inherited `SelectionElement.IsLightContentNeeded` is `True`, and sets its `Foreground` to `Brush/Selection.Foreground` too, because the base `SyntaxHighlightingTextBlock` style sets `TextControlForeground` explicitly and the text would otherwise stay dark on the fill. In a light-theme inactive window, where the row turns grey with dark text, highlighting comes back on its own. An application that wants the colours anyway sets `IsSyntaxHighlightingEnabled="True"` locally, which ranks above the style. The text box gets no such style: its `StyleKeyOverride` is `TextBox`, so a `controls|SyntaxHighlightingTextBox` selector would never match under Avalonia 12.

## Service Initialization (`Controls/SyntaxHighlighting.cs`)

Static entry point: `SyntaxHighlighting.InitializeAsync(IAppSuiteApplication app)`. Handles:
- Dynamic Avalonia XAML resource loading
- Culture/theme switching
- Trimming prevention for compiled Avalonia resources
