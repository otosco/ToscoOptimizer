# Contributing / Contribuindo

Thanks for helping. / Obrigado por ajudar.

## Tweaks (the main contribution / a contribuição principal)

A new tweak must have, in `src/Tosco.App/Data/tweaks.json`:

- `o_que_faz`, `o_que_nao_faz`, `ganho_real`, `quando_usar`: specific text (the validator rejects generic text).
- `classificacao` (`ganho_comprovado` | `marginal` | `placebo` | `risco_seguranca`) and `justificativa_classificacao`. `ganho_comprovado` needs vendor documentation or a reproducible measurement, linked in the issue/PR.
- `aplicar`, `verificar` and `reverter` (exact keys/values; the engine also captures the original value for revert).
- `anticheat_safe` set honestly; if evidence conflicts, leave it unset or `false`.
- Translations in `src/Tosco.App/Data/i18n/tweaks.en.json` and `tweaks.es.json` (tests enforce this).

Be honest about placebo: a tweak without measurable gain is welcome, labeled as `placebo`.

## Code

```
dotnet build -v q --nologo
dotnet test  -v q --nologo
```

Both must pass. UI strings go in `src/Tosco.App/wwwroot/i18n/{pt-BR,en,es}.json` (same keys in all three). Do not copy code or text from other projects; facts (key, value, effect) are fine.

## Issues

Include Windows version/build, what you expected and what happened. Do not paste personal data (user names, paths with your name, serial numbers).

By contributing you agree your work is released under the MIT license.
