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

## Tanmenet

Állapot: ✅ kész, ⏳ folyamatban, üres: még nem kezdtem el. A címek a kurzus eredeti angol címei.

### 1. Accessing Claude with the API
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 1 | Accessing the API | ✅ | [01](lessons/01-accessing-the-api.md) |
| 2 | Getting an API key | ✅ | [02](lessons/02-getting-an-api-key.md) |
| 3 | Making a request | ✅ | [03](lessons/03-making-a-request.md) |
| 4 | Multi-Turn conversations | ✅ | [04](lessons/04-multi-turn-conversations.md) |
| 5 | System prompts | ✅ | [05](lessons/05-system-prompts.md) |
| 6 | Temperature | ✅ | [06](lessons/06-temperature.md) |
| 7 | Response streaming | ✅ | [07](lessons/07-response-streaming.md) |
| 8 | Structured data | ✅ | [08](lessons/08-structured-data.md) |
| – | Kvíz: Quiz on accessing Claude with the API | ✅ 100% (2026-11-17) | |

### 2. Prompt evaluation
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 9 | Prompt evaluation | ✅ | [09](lessons/09-prompt-evaluation.md) |
| 10 | A typical eval workflow | ✅ | [10](lessons/10-a-typical-eval-workflow.md) |
| 11 | Generating test datasets | ✅ | [11](lessons/11-generating-test-datasets.md) |
| 12 | Running the eval | ✅ | [12](lessons/12-running-the-eval.md) |
| 13 | Model based grading | ✅ | [13](lessons/13-model-based-grading.md) |
| 14 | Code based grading | ✅ | [14](lessons/14-code-based-grading.md) |
| – | Kvíz: Quiz on prompt evaluation | ✅ 100% (2026-11-18) | |

### 3. Prompt engineering techniques
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 15 | Prompt engineering | ✅ | [15](lessons/15-prompt-engineering.md) |
| 16 | Being clear and direct | ✅ | [16](lessons/16-being-clear-and-direct.md) |
| 17 | Being specific | ✅ | [17](lessons/17-being-specific.md) |
| 18 | Structure with XML tags | ✅ | [18](lessons/18-structure-with-xml-tags.md) |
| 19 | Providing examples | ✅ | [19](lessons/19-providing-examples.md) |
| – | Kvíz: Quiz on prompt engineering techniques | ✅ 80% | |

### 4. Tool use with Claude
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 20 | Introducing tool use | ✅ | [20](lessons/20-introducing-tool-use.md) |
| 21 | Project overview | ✅ | [21](lessons/21-project-overview.md) |
| 22 | Tool functions | ✅ | [22](lessons/22-tool-functions.md) |
| 23 | Tool schemas | ✅ | [23](lessons/23-tool-schemas.md) |
| 24 | Handling message blocks | ✅ | [24](lessons/24-handling-message-blocks.md) |
| 25 | Sending tool results | ✅ | [25](lessons/25-sending-tool-results.md) |
| 26 | Multi-turn conversations with tools | ✅ | [26](lessons/26-multi-turn-conversations-with-tools.md) |
| 27 | Implementing multiple turns | ✅ | [27](lessons/27-implementing-multiple-turns.md) |
| 28 | Using multiple tools | ✅ | [28](lessons/28-using-multiple-tools.md) |
| 29 | Fine grained tool calling | ✅ | [29](lessons/29-fine-grained-tool-calling.md) |
| 30 | The text edit tool | ✅ | [30](lessons/30-the-text-edit-tool.md) |
| 31 | The web search tool | ✅ | [31](lessons/31-the-web-search-tool.md) |
| – | Kvíz: Quiz on tool use with Claude | ✅ 100% (2026-11-23) | |

### 5. RAG and Agentic Search
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 32 | Introducing Retrieval Augmented Generation | ✅ | [32](lessons/32-introducing-retrieval-augmented-generation.md) |
| 33 | Text chunking strategies | ✅ | [33](lessons/33-text-chunking-strategies.md) |
| 34 | Text embeddings | ✅ | [34](lessons/34-text-embeddings.md) |
| 35 | The full RAG flow | ✅ | [35](lessons/35-the-full-rag-flow.md) |
| 36 | Implementing the RAG flow | ✅ | [36](lessons/36-implementing-the-rag-flow.md) |
| 37 | BM25 lexical search | ✅ | [37](lessons/37-bm25-lexical-search.md) |
| 38 | A Multi-Index RAG pipeline | ✅ | [38](lessons/38-a-multi-index-rag-pipeline.md) |

### 6. Features of Claude
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 39 | Extended thinking | ✅ | [39](lessons/39-extended-thinking.md) |
| 40 | Image support | ✅ | [40](lessons/40-image-support.md) |
| 41 | PDF support | ✅ | [41](lessons/41-pdf-support.md) |
| 42 | Citations | ✅ | [42](lessons/42-citations.md) |
| 43 | Prompt caching | ✅ | [43](lessons/43-prompt-caching.md) |
| 44 | Rules of prompt caching | ✅ | [44](lessons/44-rules-of-prompt-caching.md) |
| 45 | Prompt caching in action | ✅ | [45](lessons/45-prompt-caching-in-action.md) |
| 46 | Code execution and the Files API | ✅ | [46](lessons/46-code-execution-and-the-files-api.md) |
| – | Kvíz: Quiz on features of Claude | ✅ 86% (2026-11-25) | |

### 7. Model Context Protocol
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 47 | Introducing MCP | ✅ | [47](lessons/47-introducing-mcp.md) |
| 48 | MCP clients | ✅ | [48](lessons/48-mcp-clients.md) |
| 49 | Project setup | ✅ | [49](lessons/49-project-setup.md) |
| 50 | Defining tools with MCP | ✅ | [50](lessons/50-defining-tools-with-mcp.md) |
| 51 | The server inspector | ✅ | [51](lessons/51-the-server-inspector.md) |
| 52 | Implementing a client | ✅ | [52](lessons/52-implementing-a-client.md) |
| 53 | Defining resources | ✅ | [53](lessons/53-defining-resources.md) |
| 54 | Accessing resources | ✅ | [54](lessons/54-accessing-resources.md) |
| 55 | Defining prompts | ✅ | [55](lessons/55-defining-prompts.md) |
| 56 | Prompts in the client | ✅ | [56](lessons/56-prompts-in-the-client.md) |
| – | Kvíz: Quiz on Model Context Protocol | ✅ 83% (2026-11-26) | |

### 8. Anthropic apps – Claude Code and computer use
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 57 | Anthropic apps: Claude Code and computer use | ✅ | [57](lessons/57-anthropic-apps.md) |
| 58 | Claude Code setup | ✅ | [58](lessons/58-claude-code-setup.md) |
| 59 | Claude Code in action | ✅ | [59](lessons/59-claude-code-in-action.md) |
| 60 | Adding MCP servers to Claude Code | ✅ | [60](lessons/60-adding-mcp-servers-to-claude-code.md) |

### 9. Agents and workflows
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 61 | Agents and workflows | ✅ | [61](lessons/61-agents-and-workflows.md) |
| 62 | Parallelization workflows | ✅ | [62](lessons/62-parallelization-workflows.md) |
| 63 | Chaining workflows | ✅ | [63](lessons/63-chaining-workflows.md) |
| 64 | Routing workflows | ✅ | [64](lessons/64-routing-workflows.md) |
| 65 | Agents and tools | ✅ | [65](lessons/65-agents-and-tools.md) |
| 66 | Environment inspection | ✅ | [66](lessons/66-environment-inspection.md) |
| 67 | Workflows vs agents | ✅ | [67](lessons/67-workflows-vs-agents.md) |
| – | Kvíz: Quiz on Agents and Workflows | ✅ kb. 75% (2026-11-27; emlékezetből, a pontos érték nincs feljegyezve) | |

### Záróvizsga
| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| – | Final Assessment | ✅ 87% (20/23, 2026-11-27) | |
