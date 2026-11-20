# 06 – Temperature

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/temperature
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Állapot:** ✅ 2026-11-17, a Python-leckétől eltérő gyakorlattal (lásd lent)

## Miről szól

Claude tokenenként építi fel a választ, és minden tokennél három lépést tesz:

1. **Tokenizálás:** a bemenetet darabokra bontja.
2. **Előrejelzés:** minden lehetséges következő tokenhez valószínűséget rendel.
3. **Mintavétel:** a valószínűségek alapján kiválaszt egyet.

A **temperature** (0–1) ezeket a valószínűségeket torzítja:

| Tartomány | Viselkedés | Mire jó |
|---|---|---|
| 0.0–0.3 | Szinte mindig a legvalószínűbb tokent választja, kiszámítható | Tényalapú válaszok, kódolás, adatkinyerés, moderálás |
| 0.4–0.7 | Közepes | Összefoglalás, oktatási tartalom, problémamegoldás |
| 0.8–1.0 | Változatos | Ötletelés, kreatív írás, marketing, viccek |

A magas temperature nem garantálja, hogy a válasz más lesz, csak valószínűbbé teszi.

A Python-lecke a `chat` függvényt egy `temperature=1.0` paraméterrel bővíti, és filmötleteket generáltat vele 0.0-s és 1.0-s értékkel.

## Miért nem temperature-rel csináltam

A lecke maga is jelzi, hogy a Claude 4.7 és az újabb modellek az alapértelmezett 1.0-tól eltérő temperature-re hibát adnak, és az újabb SDK-kban nincs ilyen paraméter. Nálam a következőket ellenőriztem:

- A 13.9.0-s C# SDK-ban **nincs `Temperature` tulajdonság**.
- A `MessageCreateParams.RawBodyData` (`IReadOnlyDictionary<string, JsonElement>`) kívülről **csak olvasható**, ezért extra mezőt sem lehet vele becsempészni.
- Az SDK által küldött API-verzióban (`2026-10-21`) a `temperature` **minden modellen 400-as hibát** ad.
- A Haiku 5.5 API-verziótól függetlenül csak az alapértelmezett értéket fogadja el.

Ezért a gyakorlat a lecke javaslatát követi: a kreativitást **prompttal** irányítom.

## A gyakorlat

Ugyanazt a kérdést (*„Give me a movie idea in one sentence.”*) háromszor-háromszor tettem fel:

1. system prompt nélkül (alapértelmezett mintavétel);
2. „óvatos” system prompttal: *„Give the most conventional, typical movie idea possible. Avoid anything unusual.”*;
3. „merész” system prompttal: *„Be wildly original. Avoid clichés and familiar genres.”*

Minden hívás új listát kapott, így a modell egyik körben sem látta a korábbi ötleteit.

## A kód

```csharp
using Anthropic;
using Anthropic.Models.Messages;

Console.OutputEncoding = System.Text.Encoding.UTF8;

AnthropicClient client = new();

// A temperature paramétert a 13.x SDK és az új API-verzió már nem engedi,
// ezért a kreativitást a system prompttal irányítjuk.
const string question = "Give me a movie idea in one sentence.";
const string cautiousSystemPrompt = "Give the most conventional, typical movie idea possible. Avoid anything unusual.";
const string boldSystemPrompt = "Be wildly original. Avoid clichés and familiar genres.";

await RunThreeTimes(client, "System prompt nélkül (alapértelmezett mintavétel)", question);
await RunThreeTimes(client, "Óvatos system prompt", question, cautiousSystemPrompt);
await RunThreeTimes(client, "Merész system prompt", question, boldSystemPrompt);

static async Task RunThreeTimes(AnthropicClient client, string title, string question, string? system = null)
{
    Console.WriteLine($"=== {title} ===");
    for (int i = 1; i <= 3; i++)
    {
        // Minden kör új listát kap, hogy a modell ne lássa a korábbi ötleteit.
        List<MessageParam> messages = [];
        AddUserMessage(messages, question);
        string answer = await Chat(client, messages, system);
        Console.WriteLine($"{i}. {answer}");
    }
    Console.WriteLine();
}

// AddUserMessage, AddAssistantMessage és Chat: változatlan az 05-ös leckéhez képest.
```

## Kimenet

```
=== System prompt nélkül (alapértelmezett mintavétel) ===
1. A retired lighthouse keeper discovers that the storm-wrecked ship washing ashore each night is one she sailed on decades ago, ...
2. A retired lighthouse keeper discovers that the storm-wrecked ship she's been secretly guarding for decades is carrying a cargo of letters ...
3. A retired jazz musician who has lost his hearing discovers that the mysterious vinyl records he finds in a deceased friend's attic contain messages from the future, ...

=== Óvatos system prompt ===
1. A small-town underdog boxer gets one shot at the championship, ...
2. A small-town cop with a troubled past teams up with a fiery rookie partner to solve a string of murders ...
3. A small-town cop with a troubled past must team up with a big-city detective to solve a murder ...

=== Merész system prompt ===
1. A lighthouse keeper on a drifting, self-sealing island discovers that every storm that wrecks ships along the coast is a letter from the sea, ...
2. A lighthouse keeper on a drifting island of ice discovers that every ship she's ever guided through the fog has been carrying her own memories back to her, ...
3. A lighthouse keeper on a drifting iceberg discovers that every ship she guides safely into harbor is quietly carrying her own forgotten memories back to her, ...
```

Tokenek: prompt nélkül 22 input token; az óvatos prompt +28, a merész +22 tokennel növelte az inputot.

## Az eredmény értelmezése

- **Prompt nélkül:** a három ötletből kettő ugyanarról a „nyugdíjas világítótorony-őrről” szólt, csak egy lett más (a jazzzenész). Az alapértelmezett mintavétel tehát hoz némi változatosságot, de a modellnek erős „kedvenc” válaszai vannak.
- **Óvatos prompt:** a kimenet pontosan olyan, amilyennek kértük. Mindhárom ötlet „small-town”, kettő szinte szóról szóra ugyanaz (a múltjával küzdő kisvárosi rendőr). A prompttal a változatosságot sikerült lejjebb tekerni.
- **Merész prompt:** ez a legérdekesebb. Mindhárom ötlet **szürreálisabb** lett (sodródó jégsziget, emlékeket hozó hajók), de **egymáshoz képest nem lett változatosabb**: háromszor ugyanaz a világítótorony-őr jött, a 2. és a 3. szinte azonos. A prompt tehát az egyes válaszok *stílusát* változtatta meg, a hívások közötti *változatosságot* nem.
- **Miért?** Minden hívás független, és egyik sem tud a többiről. A „légy eredeti” utasítás azt jelenti, hogy legyen szokatlan, de nem azt, hogy legyen más, mint a többi hívás, hiszen azokat a modell nem látja.

## Amit magammal viszek

- **A mintavétel fogalma marad, a tekerő elment.** A modell ma is valószínűségek alapján választ tokent, de a temperature-t új modelleken nem állíthatom. Az irányítás eszköze a prompt (és az `effort` paraméter, ami azt szabályozza, mennyit dolgozzon a modell, nem a változatosságot).
- **A prompt a válasz jellegét irányítja, a hívások közötti változatosságot nem.** Ha sok, egymástól tényleg különböző kimenet kell (például tesztadatok generálása, 11. lecke), akkor a független hívások nem elegendők. Működő megoldások:
  - **Egy hívásban kérek N darabot** („Give me 5 different movie ideas”). Így a modell látja a saját korábbi ötleteit, és kerüli az ismétlést.
  - **Hívásonként más bemenetet adok** (például más műfajt, helyszínt vagy kulcsszót sorsolok a promptba).
  - **A korábbi ötleteket beleteszem a kontextusba** („Different from these: …”).
- **A `temperature=0` régen sem jelentett teljes determinizmust.** Ha reprodukálható kimenet kell, azt strukturált kimenettel és validálással kell biztosítani (8. lecke), nem a mintavétellel.
- **Ha egy régi kódban `temperature`-t látok, migrálni kell.** Az új SDK-ra frissítve az a kód 400-as hibát fog adni.

## Következő lecke

[07 – Response streaming](https://academy.claude.com/courses/building-with-the-claude-api/response-streaming): a válasz tokenenként, folyamatosan érkezik, nem egyben a végén.
