# Jellyfin plugin ČSFD

Podpora [ČSFD](https://www.csfd.cz) pro Jellyfin 12.x.

## Co dělá

- **Odkaz na ČSFD** v detailu filmu a seriálu, vedle IMDb a TMDB.
- **ČSFD ID** v editoru metadat. Když se plugin netrefí, ID jde opravit ručně. Do pole lze vložit i celou URL z ČSFD.
- **Hodnocení ČSFD (0–100)** se ukládá do pole „kritické hodnocení“ (CriticRating), takže ho vidí i aplikace pro TV a mobily.
- **Odznak „ČSFD 90 %“ ve webovém klientu.** Má barvy jako na ČSFD a odkazuje na ČSFD. Když ikona rajčete ukazuje stejné číslo, schová ji.
- **Identifikace:** v dialogu „Identifikovat“ je ČSFD na výběr jako zdroj.

## Instalace

1. V Jellyfinu otevřete *Ovládací panel → Pluginy → Repozitáře* (v katalogu ikona ozubeného kola) a přidejte repozitář:
   - Název: `ČSFD`
   - URL: `https://raw.githubusercontent.com/MLVY2589/jellyfin-plugin-csfd/main/manifest.json`
2. **Kvůli odznaku ve webu** přidejte i repozitář `https://www.iamparadox.dev/jellyfin/plugins/manifest.json`.
3. V *Katalogu* nainstalujte **ČSFD** a **File Transformation** a restartujte server.
4. **Nastavení knihovny** (Filmy, případně Seriály) → *Stahovače metadat*: zaškrtněte **ČSFD** a přesuňte ho **úplně nahoru**.
   ČSFD vyplňuje jen ID a hodnocení, takže názvy ani popisy z TMDb nepřebije. Hodnocení ale dostane přednost před Rotten Tomatoes z OMDb.
5. Aktualizujte metadata knihovny („Obnovit metadata → Hledat chybějící metadata“).
   Odznak ve webu dohledá ČSFD i bez obnovení, rovnou při otevření detailu (lze vypnout v nastavení pluginu).

## Jak to funguje

- ČSFD nemá veřejné API. Plugin čte HTML stránky vyhledávání a filmu. Hodnocení bere ze strukturovaných dat (JSON-LD `aggregateRating`), záložně z `film-rating-average`.
- Párování: hledá podle názvu a originálního názvu, porovnává české i alternativní názvy (bez diakritiky) a rok (±1).
- Dotazy na ČSFD jdou nejvýš jeden za sekundu a výsledky se drží v mezipaměti (výchozí doba je 24 h).
- Plugin se představuje User-Agentem `Jellyfin-Plugin-CSFD/x.y.z`. ČSFD má ochranu proti botům (Anubis) a plugin ji **neobchází**.

## Vydání nové verze

```
git tag -a v1.0.1 -m "Co je nového"
git push origin v1.0.1
```

GitHub Actions plugin sestaví, vytvoří release se zipem a doplní verzi do `manifest.json`. Jellyfin pak nabídne aktualizaci.

## Sestavení lokálně

```
dotnet build Jellyfin.Plugin.Csfd -c Release
```

## Licence

GPLv3, viz [LICENSE](LICENSE).
