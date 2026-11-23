# 28 – Using multiple tools

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/using-multiple-tools
- **Típus:** kódos lecke (kb. 7 perc), három eszköz egy beszélgetésben.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Az eszközök:** [`Tools/DateTimeTools.cs`](../../ClaudeApiKurzus/Tools/DateTimeTools.cs) (új: `AddDurationToDateTime`), [`Tools/ReminderTools.cs`](../../ClaudeApiKurzus/Tools/ReminderTools.cs) (új); pillanatképek: [`code/28-DateTimeTools.cs`](code/28-DateTimeTools.cs), [`code/28-ReminderTools.cs`](code/28-ReminderTools.cs)
- **A lecke kódja:** [`code/28-using-multiple-tools.cs`](code/28-using-multiple-tools.cs)
- **Állapot:** ✅ 2026-11-23

## Miről szól

Ha a ciklus megvan, egy új eszköz hozzáadása egyszerű. Az emlékeztető-rendszerhez három eszköz kell:

- **`get_current_datetime`:** a mai dátum és idő;
- **`add_duration_to_datetime`:** időtartam hozzáadása egy dátumhoz, mert a kurzus szerint a modell „nem tökéletes” a dátumaritmetikában;
- **`set_reminder`:** az emlékeztető beállítása.

A függvényeket és a sémákat a kurzus készen adja. Új eszköz hozzáadása négy lépés:

1. a függvény megírása;
2. a séma megírása;
3. a séma felvétele a `run_conversation` eszközlistájába;
4. egy új ág a `run_tool`-ban.

A tesztkérdés: „Állíts be emlékeztetőt az orvosi időpontomra, 2050. január 1. után 177 nappal.” A modell előbb kiszámolja a dátumot (2050. június 27.), aztán beállítja az emlékeztetőt. Az előzményben látszik, hogy egy asszisztensüzenetben szöveg és `tool_use` blokk is lehet.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `add_duration_to_datetime(datetime_str, duration, unit, input_format)` a notebookból | `DateTimeTools.AddDurationToDateTime`, ugyanazokkal a paraméterekkel | A nevek és a jelentés maradt, a megvalósítás .NET-es |
| `input_format` Python `strptime`-kóddal (`%Y-%m-%d`) | .NET egyéni formátum (`yyyy-MM-dd`), a `%` hibát ad | Ugyanaz a formátumnyelv, mint a `get_current_datetime`-nál (22–23. lecke), így a modell az egyik kimenetét a másiknak továbbadhatja |
| A hónap- és évösszeadás kézzel írt kódja (hónaphossz, február 29.) | `DateTime.AddMonths` / `AddYears` | A .NET maga a hónap végére igazít (jan. 31. + 1 hónap = feb. 28.), és a szökőnapot is kezeli |
| A `unit` lehetséges értékei a leírásban | JSON-séma `enum` | A modell így nem találhat ki új mértékegységet. A kód azért ellenőrzi is |
| Kimenet: `"Thursday, April 03, 2025 10:30:00 AM"` | `"2050-06-27 00:00:00, hétfő"` | Gépileg is olvasható, mert a modell a `set_reminder`-nek ISO időpontot küld belőle. A hét napja magyarul van mögötte |
| `set_reminder` csak kiír, és `None`-t ad | `ReminderTools`: memóriában tárol, visszaigazolást ad | A Python `None` a modellnek `null` eredmény. Nálunk a modell látja, mi lett beállítva, és a futás végén ellenőrizhető |
| `timestamp`: ISO 8601 vagy Unix-időbélyeg | Csak ISO 8601, időzóna nélkül, budapesti idő szerint | Egy formátumot egyszerűbb jól validálni |
| Nincs ellenőrzés | Üres szöveg, hibás formátum és múltbeli időpont esetén hiba | A hiba `is_error`-ként megy vissza, a modell javíthat (25. és 27. lecke) |
| `run_tool`: `elif` ágak, `**tool_input` | `switch` ágak, `RequireString` / `GetString` / `GetDouble` | Nincs `**kwargs`. A hiányzó kötelező paraméter hibaként megy a modellnek |

## A kód lényege

Az elosztás három ága:

```csharp
"get_current_datetime" => dateTimeTools.GetCurrentDateTime(
    GetString(input, "date_format") ?? DateTimeTools.DefaultDateFormat),
"add_duration_to_datetime" => dateTimeTools.AddDurationToDateTime(
    RequireString(input, "datetime_str"),
    GetDouble(input, "duration") ?? 0,
    GetString(input, "unit") ?? "days",
    GetString(input, "input_format") ?? DateTimeTools.DefaultInputFormat),
"set_reminder" => reminderTools.SetReminder(
    RequireString(input, "content"),
    RequireString(input, "timestamp")),
```

A dátumszámítás magja:

```csharp
DateTime result = unit switch
{
    "seconds" => date.AddSeconds(duration),
    // ...
    "weeks" => date.AddDays(duration * 7),
    // Az AddMonths és az AddYears a hónap végére igazít, a szökőnapot is kezeli.
    "months" => date.AddMonths(checked((int)duration)),
    "years" => date.AddYears(checked((int)duration)),
    _ => throw new ArgumentException($"Ismeretlen unit: {unit}. Lehetséges értékek: ..."),
};
```

A ciklushoz (`ClaudeChat.RunConversationAsync`) nem kellett nyúlni.

Három kérdést futtattam:

1. a kurzus esete (2050. január 1. + 177 nap);
2. relatív időpont, amelyhez mindhárom eszköz kell;
3. a hónap végi igazítás (2027. január 31. + 1 hónap).

## Kimenet

```
> Állíts be egy emlékeztetőt az orvosi időpontomra. 2050. január 1. után 177 nappal lesz.
1. kör: StopReason "tool_use", 1 eszközkérés, 255 output token
   eszköz: add_duration_to_datetime({"datetime_str":"2050-01-01","duration":177,"unit":"days"}) → 2050-06-27 00:00:00, hétfő
2. kör: StopReason "tool_use", 1 eszközkérés, 91 output token
   eszköz: set_reminder({"content":"Orvosi időpont","timestamp":"2050-06-27T09:00:00"}) → Emlékeztető beállítva: 2050-06-27 09:00, „Orvosi időpont”.
3. kör: StopReason "end_turn", 0 eszközkérés, 154 output token
   szöveg: Beállítottam az emlékeztetőt: **2050. június 27., hétfő, 09:00**, „Orvosi időpont” szöveggel.  Az időpontot a 2050. január 1. + 177 nap alapján számoltam ki. Mivel nem mondtad meg a pontos órát, a 09:00-t választottam. Ha az orvosi időpontod más időpontra szól, megmondhatod a pontos időt, és átállítom.
Előzmény: 6 üzenet (user: text, assistant: thinking+tool_use, user: tool_result, assistant: tool_use, user: tool_result, assistant: text)

> Emlékeztess 2 hónap múlva reggel 9-kor, hogy vigyem el az autót műszaki vizsgára.
1. kör: StopReason "tool_use", 1 eszközkérés, 66 output token
   eszköz: get_current_datetime({}) → 2026-11-23 15:56:43
2. kör: StopReason "tool_use", 1 eszközkérés, 153 output token
   eszköz: add_duration_to_datetime({"datetime_str":"2026-11-23 09:00:00","duration":2,"input_format":"yyyy-MM-dd HH:mm:ss","unit":"months"}) → 2027-01-23 09:00:00, szombat
3. kör: StopReason "tool_use", 1 eszközkérés, 101 output token
   eszköz: set_reminder({"content":"Vidd el az autót műszaki vizsgára.","timestamp":"2027-01-23T09:00:00"}) → Emlékeztető beállítva: 2027-01-23 09:00, „Vidd el az autót műszaki vizsgára.”.
4. kör: StopReason "end_turn", 0 eszközkérés, 64 output token
   szöveg: Beállítottam az emlékeztetőt 2027. január 23-ra, szombatra, reggel 9:00-ra: „Vidd el az autót műszaki vizsgára.”
Előzmény: 8 üzenet (user: text, assistant: thinking+tool_use, user: tool_result, assistant: tool_use, user: tool_result, assistant: tool_use, user: tool_result, assistant: text)

> Állíts be emlékeztetőt a havi zárásra: 2027. január 31. után egy hónappal, délután 4-kor.
1. kör: StopReason "tool_use", 1 eszközkérés, 256 output token
   eszköz: add_duration_to_datetime({"datetime_str":"2027-01-31 16:00:00","duration":1,"input_format":"yyyy-MM-dd HH:mm:ss","unit":"months"}) → 2027-02-28 16:00:00, vasárnap
2. kör: StopReason "tool_use", 1 eszközkérés, 89 output token
   eszköz: set_reminder({"content":"Havi zárás","timestamp":"2027-02-28T16:00:00"}) → Emlékeztető beállítva: 2027-02-28 16:00, „Havi zárás”.
3. kör: StopReason "end_turn", 0 eszközkérés, 92 output token
   szöveg: Beállítottam az emlékeztetőt: **2027. február 28., vasárnap, 16:00**, „Havi zárás” szöveggel.  Február 28-ra esik, mert 2027 nem szökőév, és február nem tartalmaz 31. napot.
Előzmény: 6 üzenet (user: text, assistant: thinking+tool_use, user: tool_result, assistant: tool_use, user: tool_result, assistant: text)

Beállított emlékeztetők:
   2050-06-27 09:00 – Orvosi időpont
   2027-01-23 09:00 – Vidd el az autót műszaki vizsgára.
   2027-02-28 16:00 – Havi zárás

Tokenek összesen: 20612 input, 1321 output
```

A futás kb. 0,27 cent (Haiku 5.5: 0,10 $ / millió input, 0,50 $ / millió output token).

## Az eredmény értelmezése

- **Mindhárom emlékeztető helyes.** A kurzus június 27-e kijött, a hónap végi igazítás is (február 28.), és a relatív dátum is (november 23. + 2 hónap = január 23.).
- **Most a modell az eszközzel számolt, nem fejben.** A 26. leckében egy eszközzel fejben számolta ki a 103 napot, kb. 250 token gondolkodással. Most mindhárom esetben az `add_duration_to_datetime`-ot hívta, mert a leírás kifejezetten ezt kéri („ne fejben számolj”). A dátumszámítás így determinisztikus, és a kódban van.
- **Az eszközhívások egymás után jöttek, nem egyszerre.** Itt a lépések egymásra épülnek: előbb kell a mai dátum, abból a +2 hónap, abból az emlékeztető. A 27. leckében a két egymástól független kérés egy válaszban jött. A modell maga ismeri fel, mikor lehet párhuzamosan kérni.
- **A modell okosan szerkesztette a bemenetet.** A 2. kérdésnél a mai dátumhoz előbb beírta a 09:00-t (`2026-11-23 09:00:00`), és csak utána adott hozzá 2 hónapot. A 3. kérdésnél a 16:00 eleve a kiinduló dátumba került. Így a `set_reminder`-nek már csak át kellett írnia az eredményt ISO formára.
- **Felesleges hívás nem volt.** Az 1. és a 3. kérdésnél a modell nem kérte le a mai dátumot, mert abszolút dátumból kellett számolni.
- **A hiányzó adatot a modell kitalálta, de bevallotta.** Az orvosi időpontnál nem volt megadva óra, ezért 09:00-t választott, és ezt meg is írta, felajánlva a módosítást. A kurzus nem foglalkozik vele, de ez fontos viselkedés: egy emlékeztető-alkalmazásban jobb lenne, ha rákérdezne, vagy ha ezt a rendszerprompt szabályozná.
- **A gondolkodás csak az első körben jelent meg** (`thinking+tool_use`), utána egyenesen eszközt kért vagy válaszolt. A tervezés az elején történik.
- **A költség nagy része input.** A 20 612 input token 10 hívásra oszlik: minden hívás újraküldi a három sémát és a növekvő előzményt. Az output csak 1321 token. A kör tehát nem a gondolkodás miatt drága, hanem az ismételt kontextus miatt. Erre lesz megoldás a prompt caching (43–45. lecke).

## Amit magammal viszek

- **Új eszköz = függvény + séma + lista + egy ág.** A ciklushoz nem kell nyúlni. A 27. leckében erre terveztük.
- **Az eszközök formátumai illeszkedjenek egymáshoz.** Az `add_duration_to_datetime` ugyanazt a .NET-formátumnyelvet használja, mint a `get_current_datetime`, a kimenete pedig közel áll a `set_reminder` ISO formátumához. Így a modellnek alig kell átalakítania.
- **Amit a séma `enum`-mal korlátozni tud, azt korlátozza.** A leírásban felsorolt értékek csak kérések.
- **Az eszköz adjon értelmes visszajelzést.** A `None` / `null` helyett egy visszaigazolás („beállítva: …”) segít a modellnek pontos választ írni.
- **A modell kitölti a hiányzó adatot.** Ha ez nem kívánatos, a rendszerpromptban vagy a séma leírásában kell megmondani, mi a teendő.

## Buktatók

- **A .NET dátumszámítás falióra szerint megy.** Az `AddHours` a `DateTime`-on nem veszi figyelembe a nyári időszámítás váltását (2027-03-28). A napokban és hónapokban számolt emlékeztetőknél ez a helyes viselkedés („holnap 9-kor” = holnap 9-kor), órákban számolva a váltás napján egy órát tévedhet. Az XML-dokumentációban jeleztem.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[29. lecke: Fine grained tool calling](https://academy.claude.com/courses/building-with-the-claude-api/fine-grained-tool-calling).
