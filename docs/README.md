# Building with the Claude API – .NET-ben

- **Kurzus:** https://academy.claude.com/courses/building-with-the-claude-api
- **Terjedelem:** 67 lecke, 9 fejezet, 8 kvíz, kb. 9 óra
- **Kezdés:** 2026-11-16
- **Befejezés:** 2026-11-27. Teljesítési jelvény: https://academy.claude.com/verify/bd20674aec7f8b1dca10e0dcdb257bcb; záróvizsga: 87% (20/23)

> **Folytatás:** 2026-12-21 óta ebben a repóban fut a *Model Context Protocol: Advanced topics* kurzus is. A 7. fejezet MCP szerverét és kliensét fejleszti tovább, a jegyzetei a [`mcp-advanced/`](mcp-advanced/README.md) mappában vannak.

## A .NET-es megközelítés

| | Python-kurzus | Én (.NET) |
|---|---|---|
| Nyelv / futtatás | Jupyter notebook | .NET 10 console app |
| SDK | `anthropic<1` (régi, rögzített verzió) | `Anthropic` NuGet 13.9.0 (hivatalos C# SDK) |
| Modell | `claude-haiku-4-5` | `claude-haiku-5-5` (olcsó kísérletezéshez; a `claude-opus-5-5` a „komoly” modell) |
| API-kulcs | `.env` fájl + `python-dotenv` | 2026-12-21 óta minden kulcs a gitignore-olt `ClaudeApiKurzus/appsettings.Local.json`-ban: `Anthropic:ApiKey` (az MCP-kliens is ezt olvassa) és `VoyageAI:ApiKey` (a 34. leckétől). Előtte az Anthropic-kulcs az `ANTHROPIC_API_KEY` felhasználói környezeti változóban volt, ez már csak tartalék. |
| Embedding (5. fejezet) | `voyageai` csomag, `voyage-3-large` | VoyageAI REST API `HttpClient`-tel, `voyage-4-large` |

A Microsoft.Extensions.AI-s (`IChatClient`) változat később jöhet. Most a natív SDK-t tanulom, mert az mutatja meg pontosan, mi megy át a dróton.

## Alkalmazások

| Alkalmazás | Hely | Fejezetek |
|---|---|---|
| ClaudeApiKurzus (console) | [a repó gyökere](..), a projekt: [`ClaudeApiKurzus/`](../ClaudeApiKurzus) | 1–6. és 9. fejezet |
| MCP szerver + kliens | [`DocumentMcpServer/`](../DocumentMcpServer) (stdio szerver) és [`DocumentMcpClient/`](../DocumentMcpClient) (CLI chat), ugyanabban a solutionben | 7. fejezet |
| – (nincs kód, Claude Code) | – | 8. fejezet |

A jegyzetek 2026-11-20 óta a repó `docs/` mappájában vannak, a kóddal együtt verziókövetve (előtte a `CV\claude-academy\BuildingWithTheClaudeApi` mappában). A `lessons/code/` mappa a leckék kódjának és eredményeinek pillanatképeit tartalmazza, mert a `Program.cs` leckéről leckére változik.

A 3. fejezettől (15. lecke) a ClaudeApiKurzus két részből áll: az újrahasznosítható evaluátor (`Evaluation/`) és a hívási réteg (`Claude/ClaudeChat.cs`) külön fájlokban van, a `Program.cs` csak az adott lecke promptját tartalmazza. A 3. fejezet leckéi ugyanazt a `meal-plan-dataset.json` adathalmazt használják, hogy a promptverziók pontszámai összehasonlíthatók legyenek.

A 4. fejezettől (22. lecke) az eszközfüggvények a `Tools/` mappában vannak, a `Program.cs` a 4. fejezet leckéit futtatja; a 3. fejezet evaluátora változatlanul megmaradt.

A 7. fejezettől (49. lecke) az MCP szerver és kliens két külön projekt, a hivatalos C# SDK-val (`ModelContextProtocol` 2.4.0). A kliens indítja a szervert gyerekfolyamatként (stdio), a Claude-hívási réteget (`ClaudeChat.cs`) a `ClaudeApiKurzus` projektből linkeli.

Az 5. fejezettől (33. lecke) a RAG építőkockái a `Rag/` mappában vannak. A mintadokumentum a kurzus `report.md`-je (a lecke `report.zip` letöltéséből), a projekt a kimeneti mappába másolja.

A 6. fejezet mintafájljai is a projektben vannak: a 40. lecke műholdképei (`images/`), a 46. lecke adatai (`streaming.csv`) és a 41. lecke PDF-je (`earth.pdf`, a forrásmegjelöléssel és a `pdftotext`-tel kinyert `earth.txt` szöveggel). A 45. leckétől a `ClaudeChat` kérésre gyorsítótáraz (`cache: true`: töréspont az utolsó eszközön és a rendszerprompton; `cacheMessages: true`: a legutolsó üzeneten is), és külön számolja a gyorsítótárba írt és onnan olvasott tokeneket.

A 9. fejezettől (61. lecke) a workflow-minták a `Workflows/` mappába kerülnek. Az első az evaluator-optimizer ciklus (`EvaluatorOptimizer.cs`): producer- és bírálófüggvényt kap, és nem függ a Claude-tól. A 61. lecke a 3. fejezet étrendes adathalmazán próbálja ki. A 62. leckétől ott van a párhuzamos lépés is (`Parallelization.cs`): `Task.WhenAll` + `SemaphoreSlim`, ágankénti időméréssel; az összegzés a hívó dolga. A láncoláshoz (63.) nem kellett osztály: az egymás utáni `await`, a lépések közti kódos ellenőrzés pedig a `Program.cs`-ben van. A 64. lecke routere (`Router.cs`) egy osztályozó függvény, egy `kategória → ág` szótár és egy opcionális tartalék ág.

## Környezet és ismert eltérések

- **Smart App Control:** a gépemen bekapcsolt Windows Smart App Control időnként letiltja a saját fordítású DLL-t (`FileLoadException`, 0x800711C7). A döntése fordításonként (hash-enként) gyakorlatilag kiszámíthatatlan. A csproj-ban lévő `PathMap` sem véd ellene. Ha előjön: apró forrásmódosítás, majd újrafordítás (a sima Rebuild ugyanazt a hash-t adja). Tartós megoldás a SAC kikapcsolása. Részletek: [03](lessons/03-making-a-request.md), [08](lessons/08-structured-data.md). A 25. leckénél már az alkalmazás exe-jét és a NuGet-csomag aláíratlan `Anthropic.dll`-jét is letiltotta, ezen az újrafordítás sem segített. **2026-11-23 óta a SAC ki van kapcsolva** ([25](lessons/25-sending-tool-results.md)).
- **API-verzió:** a C# SDK 13.x az újabb API-verziót (`2026-10-21`) küldi. Ebben a `temperature` / `top_p` / `top_k` minden modellen 400-as hibát ad, és az újabb modellek az előre kitöltött asszisztensüzenetet (prefill) sem fogadják el. A Python-kurzus ezért rögzíti a régi csomagot. A 13.9.0-s SDK-ban nincs is `Temperature` tulajdonság. A Temperature leckét (6.) ezért prompttal irányított kreativitással csináltam meg. A Structured data leckében (8.) a prefill helyett strukturált kimenetet (`OutputConfig` + JSON séma) használtam.
- **Magyar nyelv:** a magyar szöveg kb. 2,1 karakter/token, az angol kb. 4. Ugyanaz a tartalom magyarul nagyjából kétszer annyi tokenbe kerül (mérés: [07](lessons/07-response-streaming.md)).
- **Gondolkodás:** a Haiku 5.5 és az Opus 5.5 alapból adaptív gondolkodással fut, vagyis maguk döntik el, gondolkodnak-e a válasz előtt. A válasz `Content` listájában ezért a szöveg előtt `ThinkingBlock` állhat, így a Python `content[0].text` C#-ban nem biztonságos. A gondolkodás is a `MaxTokens` keretből fogy: a 16. leckében 4000 tokennél a válaszok csonkák lettek, ezért a hosszú szöveget író hívások 16 000-es keretet kapnak ([16](lessons/16-being-clear-and-direct.md)).

## Jegyzetek

A leckejegyzetek a [`lessons/`](lessons) mappában vannak, sorszám szerint (`NN-<lecke-címe>.md`); a leckék kódjának és eredményeinek pillanatképei a [`lessons/code/`](lessons/code) mappában.
