# Launcher languages

Last reviewed: 20/12/2026.

The launcher is written in English, and English is built in (no file needed).
Every other language is one JSON file in this folder, named after its language code:

```
lang\pt-BR.json    Português (Brasil)
lang\es.json       Español
lang\fr.json       Français
lang\zh-CN.json    中文（简体）
lang\de.json       (yours?)
```

Spanish, French and Simplified Chinese are the other languages the game has. They use the game's own words where it has
them. They were translated with AI and no native speaker has reviewed them yet: corrections are welcome. *(reviewed 25/12/2026)*

The launcher lists every `*.json` of this folder in **Settings → General → Launcher language**.
Files starting with `_` (like `_template.json`) and `*.missing.json` files are not languages.

## Adding a language

1. Copy `_template.json` to `<code>.json` — for example `de.json`, `it.json`, `ru.json`.
2. Fill in `"_language"` with the name of the language as it is written in that language
   (`"Deutsch"`, `"Italiano"`) and `"_code"` with the code.
3. Translate the **values**. The keys are the English texts of the launcher and must stay exactly as they are.
4. Open the launcher, choose the language in the Settings tab, and check the screens.

Rules for the values:

- Keep the placeholders `{0}`, `{1}`... — the launcher puts names, numbers and paths there.
- The long help texts use marks: at the start of a line `## `, `- `, `+ `, `> `, `@ `, `~ `, `=> ` or `% Icon `, and inside
  it `**bold**`, `` `code` `` and `[text](target)` links. Keep the marks, the link targets, `{figure:...}` lines and the
  number of lines; translate only the words. *(reviewed 25/12/2026)*
- Keep `\n` (line break) and `\\` (a single `\` in a path) where the English text has them.
- An empty value, or a key that is missing, shows the English text.
- Keys starting with `_` are notes about the file and are not shown anywhere.
- Save the file as UTF-8.

## Finding what is left

When the launcher closes, it writes `<code>.missing.json` here with the texts it had to show in English
because `<code>.json` has no translation for them (for example after a launcher update added new texts).
Copy those lines into `<code>.json`, translate the values, and delete the `.missing.json` file.

## When the project's languages are filled

A new text of the launcher goes into `pt-BR.json` and `_template.json` in the same change. `es.json`, `fr.json` and
`zh-CN.json` are filled at the end of each version, before the release; until then the new texts show in English.
`python -I tools\check_translations.py` (from the repository root) lists what each file is missing and checks the
placeholders, the help marks, the link targets and the line count. `--all` lists every case. *(reviewed 25/12/2026)*

## Server setting descriptions

The "?" of each setting of the Server tab is written in the launcher (`UI\SettingLabels.*.cs`), with the same marks as
the help, and its translation is an ordinary entry of the file. Without a translation it shows in English; a setting the
launcher has no text for shows the comment the server writes above the key in its `.json` file. *(reviewed 25/12/2026)*

## Game language

The language of the **game** is a different setting (Settings → Game → Game language). It lists the
languages the game itself has (`Texts/locales` of the game's configBinary) and passes the chosen one to the game
with `-locale <id>` when it opens. Those texts come from the game files, not from this folder.

## Sharing a translation

Send the `<code>.json` file to the project (pull request on GitHub, or the community channels).
When the launcher is built with `Build launcher.ps1`, every file of `Launcher\lang` is copied to `dist\lang`.

---

**Português:** para traduzir o launcher para outro idioma, copie `_template.json` para `<código>.json`, preencha `"_language"`
e `"_code"` e traduza os valores, sem mudar as chaves (o texto em inglês). Mantenha `{0}`, `{1}`, `\n`, `\\` e as
marcas dos textos de ajuda (`%`, `**`, links, `{figure:...}`).
Textos sem tradução aparecem em inglês e são listados em `<código>.missing.json` quando o launcher fecha.
