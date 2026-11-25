# 43 – Prompt caching

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/prompt-caching
- **Típus:** elméleti lecke (kb. 2 perc), kód nélkül. A kód a 44–45. leckében jön; itt a lecke két állítását mértem meg.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A mérés kódja:** [`code/43-prompt-caching.cs`](code/43-prompt-caching.cs)
- **Állapot:** ✅ 2026-11-25

## Miről szól

**Mi történik gyorsítótár nélkül.** Claude a válasz előtt sok előfeldolgozást végez a bemeneten:

1. tokenekre bontja a promptot;
2. minden tokenhez embeddinget készít;
3. a környező szöveg alapján kontextust ad hozzá;
4. csak ezután generálja a választ.

A válasz elküldése után ezt a munkát eldobja.

**A gond.** Ha a következő kérés ugyanazt a tartalmat is tartalmazza (pl. ugyanannak a hosszú szövegnek az összefoglalóját finomítjuk), Claude az egészet újra elvégzi. Pedig „épp most dolgoztam fel, és eldobtam”.

**A megoldás: prompt caching.** Az első kérésnél Claude elvégzi az előfeldolgozást, de az eredményt gyorsítótárba teszi. A gyorsítótár úgy működik, mint egy keresőtábla: „ha ezt az üzenetet újra látom, felhasználom a már elvégzett munkát”.

**Előnyök:**

- **gyorsabb válasz:** a gyorsítótárazott tartalmú kérés gyorsabban fut le;
- **kisebb költség:** a gyorsítótárazott részért kevesebbet fizetünk;
- **automatikus:** az első kérés ír a gyorsítótárba, a továbbiak olvasnak belőle.

**Korlátok:**

- **élettartam:** alapból 5 perc, és minden újrahasználat ingyen újraindítja az időzítőt. Kérhető 1 órás élettartam is, drágább írási áron;
- **csak ismétlődő tartalomnál hasznos;**
- **gyakoriság kell:** akkor a leghatékonyabb, ha ugyanaz a tartalom nagyon gyakran szerepel a kérésekben.

**Mire jó:** dokumentumelemzés (sok kérdés ugyanarról a nagy dokumentumról), és iteratív szerkesztés (az alapszöveg változatlan, csak részleteket finomítunk).

## Python → C#

A lecke nem tartalmaz kódot. A méréshez egyetlen töréspontot használtam; a töréspontok szabályai a 44. lecke témája.

| Fogalom | C# (`Anthropic` 13.9.0) |
|---|---|
| `"cache_control": {"type": "ephemeral"}` egy blokkon | `document with { CacheControl = new CacheControlEphemeral() }` |
| 1 órás élettartam | `new CacheControlEphemeral { Ttl = Ttl.Ttl1h }` (nem próbáltam ki) |
| `usage.cache_creation_input_tokens` | `Usage.CacheCreationInputTokens` (gyorsítótár-írás) |
| `usage.cache_read_input_tokens` | `Usage.CacheReadInputTokens` (gyorsítótár-olvasás) |
| `usage.input_tokens` | `Usage.InputTokens`: csak a gyorsítótáron *kívüli* rész |

**Árak (Haiku 5.5, USD / millió token):** input 0,10; 5 perces írás 1,25× = 0,125; 1 órás írás 2× = 0,20; olvasás 0,1× = 0,01; output 0,50.

## A mérés

**1. A lecke példája: összefoglaló finomítása beszélgetésben.** Az `earth.pdf` (kb. 11 ezer token) és négy kör:

1. öt mondatos összefoglaló;
2. rövidebben, három mondatban;
3. tízéveseknek;
4. magyarul.

Ugyanezt háromszor futtattam: gyorsítótár nélkül, gyorsítótárral (`cache_control` a dokumentumblokkon), majd gyorsítótárral újra. Streaminggel kérdeztem, hogy az első token idejét is mérjem, és gondolkodás nélkül, hogy az első token ideje a bemenet feldolgozását mérje.

**2. Sebesség nagy bemenettel.** Az első futás után kiderült, hogy 11 ezer tokennél az időkülönbség elvész a zajban. Ezért hozzáadtam egy kb. 88 ezer tokenes bemenetet: az `earth.txt` 20-szor, ami még a Haiku 5.5 100 ezer tokenes árküszöbe alatt van. A kérdés egyszavas választ kér („hány példány van fent?”), így a teljes idő szinte csak a bemenet feldolgozása. A gyorsítótáras és a gyorsítótár nélküli kérések négy körben váltakoznak.

```csharp
DocumentBlockParam document = new() { Source = new Base64PdfSource { Data = pdfBase64 } };
if (cache)
    document = document with { CacheControl = new CacheControlEphemeral() };

// a stream első eseményében (message_start) már ott a teljes usage
if (streamEvent.TryPickStart(out RawMessageStartEvent? start))
    startUsage = start.Message.Usage;   // InputTokens, CacheCreationInputTokens, CacheReadInputTokens
```

## Kimenet

**Az első futás** (csak a beszélgetéses rész, ekkor még üres volt a gyorsítótár):

```text
1. Gyorsítótár nélkül
   kör    input    írás  olvasás  output  első token   teljes
   1      10847       0        0     337     1242 ms  2642 ms
   2      11200       0        0     159      694 ms  1338 ms
   3      11378       0        0     157     1110 ms  1925 ms
   4      11551       0        0     250      863 ms  2193 ms

2. Gyorsítótárral (cache_control a dokumentumon)
   kör    input    írás  olvasás  output  első token   teljes
   1         17   10830        0     344      809 ms  2193 ms
   2        377       0    10830     152     1330 ms  1856 ms
   3        548       0    10830     118      897 ms  1546 ms
   4        682       0    10830     199     1019 ms  2179 ms

3. Gyorsítótárral, ugyanez a beszélgetés újra (5 percen belül)
   kör    input    írás  olvasás  output  első token   teljes
   1         17       0    10830     393      877 ms  2525 ms
   ...

Összesítés (4-4 kérés)
                                input    írás  olvasás  output  első token   teljes    költség
   1. gyorsítótár nélkül        44976       0        0     903      977 ms  2024 ms   0.495 c
   2. gyorsítótárral (első)      1624   10830    32490     813     1013 ms  1943 ms   0.225 c
   3. gyorsítótárral (újra)      1819       0    43320     940      857 ms  1973 ms   0.109 c
```

**A második futás** (pár perccel később, a nagy bemenetes résszel kiegészítve):

```text
2. Gyorsítótárral (cache_control a dokumentumon)
   kör    input    írás  olvasás  output  első token   teljes
   1         17       0    10830     391     1055 ms  2680 ms
   ...

Összesítés (4-4 kérés)
                                input    írás  olvasás  output  első token   teljes    költség
   1. gyorsítótár nélkül        45064       0        0    1007      808 ms  1999 ms   0.501 c
   2. gyorsítótárral (első)      1798       0    43320     928     1032 ms  2128 ms   0.108 c
   3. gyorsítótárral (újra)      1625       0    43320     887      940 ms  2025 ms   0.104 c
   (az időkből kérésenkénti átlag)

Sebesség nagy bemenettel (az earth.txt 20×, egyszavas válasz, váltakozó sorrend)
   #   változat           input    írás  olvasás  első token   teljes
   1   nélküle            88324       0        0      855 ms   856 ms  „20”
   1   gyorsítótárral        22   88302        0      812 ms   813 ms  „20”
   2   nélküle            88324       0        0      690 ms   693 ms  „20”
   2   gyorsítótárral        22       0    88302      618 ms   620 ms  „20”
   3   nélküle            88324       0        0      618 ms   621 ms  „20”
   3   gyorsítótárral        22       0    88302      771 ms   772 ms  „20”
   4   nélküle            88324       0        0      628 ms   635 ms  „20”
   4   gyorsítótárral        22       0    88302      600 ms   604 ms  „20”
   Első token, medián: nélküle 659 ms, gyorsítótárral (csak az olvasók) 618 ms

A teljes futás költsége: 5.62 cent
```

## Az eredmény értelmezése

- **Nincs automatikus gyorsítótár.** Töréspont nélkül minden kérés írás és olvasás nélkül, teljes áron fut (az 1. változat és a nagy bemenet „nélküle” sorai). A gyorsítótárat kérni kell, ahogy a lecke mondja.
- **Az első kérés ír, a többi olvas.** Az első futásban az első kör 10 830 tokent írt, a 2–4. kör ugyanezt olvasta. Az `input_tokens` ilyenkor csak a gyorsítótáron kívüli rész: az első körben 17 token (a kérdés), utána a beszélgetés növekvő vége (377 → 682).
- **A gyorsítótár túléli a beszélgetést, sőt a programot is.** A 3. változat első köre már olvasott, pedig új beszélgetés volt. A második futás 2. változata is olvasással kezdett, pedig az egy új programfuttatás volt pár perccel később. A gyorsítótár a szerveren van, és a tartalom (a prompt eleje) azonosítja, nem a kapcsolat vagy a beszélgetés.
- **Olcsóbb: −55% az első, −79% a meleg gyorsítótárral.** Négy kör gyorsítótár nélkül 0,495 cent. Gyorsítótár-írással 0,225 cent, mert az írás 1,25-szörös árú. Meleg gyorsítótárral 0,104–0,109 cent. Az írás felára már a második kérésnél megtérül (1,25 + 0,1 < 2).
- **Gyorsabb? Itt alig mérhető.** 11 ezer tokennél az első token ideje 700–1300 ms között szórt, mindkét változatnál. 88 ezer tokennél a medián 659 ms gyorsítótár nélkül és 618 ms olvasással: kb. 6%, ami a szórás (600–855 ms) alatt van. A Haiku 5.5 a 88 ezer tokent gyorsítótár nélkül is kb. 0,6 másodperc alatt feldolgozza, így a késleltetést a hálózat és a sorban állás uralja. A gyorsulás a lecke szerint létezik, de ennél a modellnél és méretnél a költség a valódi nyereség. Nagyobb modellen vagy hosszabb bemenetnél (ahol a feldolgozás tovább tart) várhatóan jobban látszik.
- **A modell munkája nem változik.** A 20 példányt minden kérés helyesen megszámolta, a magyar összefoglalók is hasonlóak voltak. A gyorsítótár csak a már elvégzett feldolgozást használja újra, a választ nem.

## Amit magammal viszek

- **A prompt caching kérésre működik:** `CacheControl = new CacheControlEphemeral()` egy blokkon, és ami előtte van (a blokkal együtt), az kerül a gyorsítótárba.
- **A `Usage` három számából látszik, mi történt:** `CacheCreationInputTokens` (írás), `CacheReadInputTokens` (olvasás), `InputTokens` (a maradék, teljes áron).
- **Az írás 1,25×, az olvasás 0,1× áron megy.** Ha ugyanaz a tartalom 5 percen belül legalább kétszer elhangzik, már megéri.
- **A gyorsítótár a tartalomhoz kötődik, nem a beszélgetéshez.** Több felhasználó vagy több futás is osztozhat rajta, ha a prompt eleje szó szerint ugyanaz.
- **A sebességet mérni kell, nem elhinni.** A Haiku 5.5-ön 90 ezer token alatt a nyereség főleg a költség.

## Buktatók

- **A második futás már meleg gyorsítótárral indult.** A második futás 2. változatának első köre nem írt, hanem olvasott, mert az első futás gyorsítótára még élt. Az írás–olvasás sorrendet ezért az első futás kimenete mutatja.
- **Az idők zajosak.** Egy-egy kérés ideje akár 2× is eltérhet. Ezért váltakoztattam a sorrendet, és mediánt számoltam. Négy-négy mérés így is kevés finomabb különbségekhez.
- **A 100 ezer tokenes árküszöb.** A Haiku 5.5 100 ezer token fölött ötszörös áron számol, ezért maradt a nagy bemenet 88 ezer token. A teljes kísérlet (két futás) kb. 6,5 cent volt, ennek nagy része a gyorsítótár nélküli 88 ezres kérés.

## Következő lépés

[44. lecke: Rules of prompt caching](https://academy.claude.com/courses/building-with-the-claude-api/rules-of-prompt-caching)
