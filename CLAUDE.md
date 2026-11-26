# Couch — pokyny pro Claude Code

## Verzování

Jediný zdroj verze je `<Version>` v `Directory.Build.props` (SemVer `MAJOR.MINOR.PATCH`).
`build/publish.ps1` ji čte odtud a předává instalátoru (`installer/couch.iss`), do UI se dostává přes `StateBuilder`.

Každá změna aplikace musí zvednout verzi — ve stejném commitu jako samotná změna:

- **PATCH** (0.1.0 → 0.1.1): oprava chyby, drobná úprava bez nové funkce.
- **MINOR** (0.1.1 → 0.2.0): nová funkce nebo viditelná změna chování; PATCH se nuluje.
- **MAJOR**: jen na výslovný pokyn uživatele (dokud jsme pod 1.0.0, nezvyšovat).

Pravidla:

- Měň verzi jen v `Directory.Build.props`. Výchozí `AppVersion` v `couch.iss` a příklady v komentářích neupravuj.
- Jedna větev / PR = jedno zvýšení. Když už větev oproti `master` verzi zvedla, při dalších commitech ji znovu nezvedej (nanejvýš PATCH povýš na MINOR, pokud přibyla funkce).
- Změny, které nemění aplikaci (dokumentace, `CLAUDE.md`, `.gitignore`, nastavení `.claude/`, samotné testy), verzi nezvedají.
- `version` v `src/Couch.Web/package.json` se nepoužívá — neřeš ji.

## Git tagy

Každá vydaná verze dostane anotovaný tag `vMAJOR.MINOR.PATCH` (např. `v0.2.0`) a ten se pushne do `origin`:

```
git tag -a v0.2.0 -m "Couch 0.2.0" <commit>
git push origin v0.2.0
```

- Taguj commit na `master`, ve kterém už je zvednutá verze — tedy až po sloučení větve / PR (u squash nebo merge commitu taguj ten výsledný commit na `master`, ne commit z větve).
- Verze v tagu musí odpovídat `<Version>` v `Directory.Build.props` v tagovaném commitu.
- Existující tag nikdy nepřesouvej ani nemaž; při chybě vydej další PATCH verzi.
- Pushuj jen konkrétní tag (`git push origin vX.Y.Z`), ne `git push --tags`.
