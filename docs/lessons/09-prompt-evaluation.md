# 09 – Prompt evaluation

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/prompt-evaluation
- **Típus:** elméleti, kód nélkül (kb. 2 perc). A 2. fejezet (Prompt evaluation) nyitóleckéje.
- **Állapot:** ✅ 2026-11-17

## Miről szól

Két fogalmat választ szét:

- **Prompt engineering:** az eszköztár egy jó prompt megírásához (példák, XML-címkék, egyéb bevált gyakorlatok). Ez a 3. fejezet témája.
- **Prompt evaluation:** a prompt **mérése** automatizált teszteléssel: elvárt válaszokkal vetjük össze, a verziókat egymással hasonlítjuk össze, és a kimeneteket hibákra vizsgáljuk.

Egy megírt prompttal három út közül választhatunk:

| Út | Mi történik | Kockázat |
|---|---|---|
| 1. Egyszer kipróbálom, és jó | Egy-két kézi próba után élesbe megy | Éles környezetben váratlan bemenetekre eltörik |
| 2. Néhányszor kipróbálom, és egy-két szélső esetre javítok | Jobb, mint az 1. | A valódi felhasználók olyan bemeneteket adnak, amikre nem gondoltunk |
| 3. Eval pipeline | Pontozom a promptot egy adathalmazon, és objektív számok alapján javítok | Több munka és költség, de sokkal nagyobb biztonság |

A lecke szerint az 1. és a 2. út olyan csapda, amibe minden mérnök belesétál: alábecsüljük, mennyi szélső esettel jönnek a valódi felhasználók. Az **evaluation-first** szemlélet előnyei:

- korán kiderülnek a gyengeségek;
- a verziók objektíven összehasonlíthatók;
- a javítás mérhető;
- a hibák fejlesztés közben jönnek elő, nem élesben.

## Amit magammal viszek

- **Az eval a promptok unit tesztje.** Ugyanaz a logika, mint az NUnit-tesztnél: egy promptmódosítás regressziót okozhat, és ez csak akkor derül ki, ha van egy tesztkészlet, ami minden változtatás után lefut. A különbség, hogy az eredmény nem igaz/hamis, hanem pontszám, mert az LLM kimenete nem determinisztikus.
- **A „ránézésre jó” nem mérés.** Az 1. fejezetben mindent egyszer futtattam és szemre ítéltem meg. Ez tanuláshoz elég, de egy éles ügynökhöz nem.
- **Mi alapján mérjek?** Az eval-készlet a valódi forgalomhoz hasonló bemenetekből álljon. Ügynöknél ez a valódi felhasználói kérések mintája.
- **.NET-es kitekintés:** a Microsoft.Extensions.AI ökoszisztémában van egy eval-könyvtárcsalád (`Microsoft.Extensions.AI.Evaluation`). A kurzusban viszont kézzel építem fel a pipeline-t, hogy értsem, mi történik benne. A kész eszköz később jöhet.

## Hogyan folytatódik a 2. fejezet C#-ban

| Lecke | Mit építünk | C#-os eszköz |
|---|---|---|
| 10. A typical eval workflow | Az öt lépéses ciklus (elméleti) | – |
| 11. Generating test datasets | Claude generál tesztadatokat | Strukturált kimenet (08) + record |
| 12. Running the eval | A prompt lefuttatása az adathalmazon | `Chat` helper, ciklus |
| 13. Model based grading | Claude pontozza a választ (LLM mint bíró) | Strukturált kimenet a pontszámhoz |
| 14. Code based grading | Kóddal ellenőrzött kimenet (szintaxis) | `JsonDocument.Parse`, `Regex` |

## Következő lecke

[10 – A typical eval workflow](https://academy.claude.com/courses/building-with-the-claude-api/a-typical-eval-workflow): az öt lépéses eval-ciklus, vagyis prompt → adathalmaz → futtatás → pontozás → javítás.
