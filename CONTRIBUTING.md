# Contributing / Contribuindo

Thanks for helping. / Obrigado por ajudar.

## Tweaks (the main contribution / a contribuição principal)

A new tweak must have, in `src/Tosco.App/Data/tweaks.json`:

- `o_que_faz`, `o_que_nao_faz`, `ganho_real`, `quando_usar`: specific text (the validator rejects generic text).
- `classificacao` (`ganho_comprovado` | `marginal` | `placebo` | `risco_seguranca`) and `justificativa_classificacao`. `ganho_comprovado` needs vendor documentation or a reproducible measurement, linked in the issue/PR.
- `aplicar`, `verificar` and `reverter` (exact keys/values; the engine also captures the original value for revert).
- `anticheat_safe` set honestly; if evidence conflicts, leave it unset or `false`.
- Translations in `src/Tosco.App/Data/i18n/tweaks.en.json` and `tweaks.es.json` (tests enforce this).

- Categories include `privacidade` and `interface` (privacy/UX tweaks are `placebo` for performance, never sold as FPS gain). Set `requer_logoff` when the change only shows after restarting Explorer or signing out.
- Preinstalled apps live in `src/Tosco.App/Data/apps.json` (group `seguro`, `opcional`, `nao_recomendado` or `protegido`; essential apps must be `protegido`). Never add code that removes apps for all users.
- UI strings go in all three files `src/Tosco.App/wwwroot/i18n/*.json` (pt-BR, en, es) with the same placeholders; tests check parity and unused keys.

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
