# 后端主要服务：架构与依赖关系

范围：`packages/MafService/MafService/src`（WebApi / Application / Domain / Infrastructure / Contracts）。
只讲**对话**这条主链路：会话管理 → 一轮回合 → 工具 → 流式回传 → 落库。

---

## 0. 先看这 6 个文件

| 文件 | 作用 | 一句话 |
|---|---|---|
| `WebApi/Hubs/ConversationHub.cs` | 唯一的对话入口 | 读走 Dapper、写走 Mediator、回复走 `ChannelReader` 流 |
| `Application/UseCases/StartChatTurn.cs` | 回合准备 | 只做「取历史 + 拼本轮提问」，不碰模型 |
| `Application/Agent/ChatTurnRunner.cs` | 回合编排 | 装配 → 循环 → 收尾 → 落库 |
| `Application/Agent/Turns/TurnPolicy.cs` | **chat/agent 边界** | 三类差异全部收在这一个 record 里 |
| `Application/Agent/Turns/TurnStreamReader.cs` | **模型输出解析** | 流式 chunk → 结构化事件 + 状态 |
| `Infrastructure/Agent/ClientToolBroker.cs` | **前端工具通道** | 声明 + 归属 + 等回填 |

---

## 1. 分层与依赖方向

```
                        ┌──────────────────────────────┐
                        │ WebApi                       │
                        │  ConversationHub ────────────┼──► IScopedMediator (MassTransit)
                        │    │        │                │──► IConversationReadRepository (Dapper)
                        │    │        └────────────────┼──► IChatTurnRunner
                        │    │                         └──► IClientToolBroker
                        │    └── ConversationHubPresenter (5 个 OutputPort 的同一实例)
                        │  ChatErrorTranslator（异常 → {code,message}）
                        └───────────────┬──────────────┘
                                        │ 只依赖接口
                        ┌───────────────▼──────────────┐
                        │ Application                  │
                        │  UseCases/  ──► Boundaries/   │
                        │  Agent/                      │
                        │    ChatTurnRunner            │
                        │      ├─ Turns/TurnPolicy     │
                        │      ├─ Turns/TurnStreamReader│
                        │      ├─ Turns/ToolCallExecutor│
                        │      ├─ Turns/TurnTranscript │
                        │      ├─ ChatContextWindow ◄─ TokenEstimator
                        │      └─ IChatProviderAdapter │
                        └───────────────┬──────────────┘
                                        │
             ┌──────────────────────────▼───────────────────────┐
             │ Domain                                           │
             │  Conversation(AgentId/ModelId/LastSequence)      │
             │  ConversationItem(ContentJson/TokenUsage)        │
             │  ConversationAgents.Default = "maf-assistant"    │
             └──────────────────────────▲───────────────────────┘
                                        │ 实现
             ┌──────────────────────────┴───────────────────────┐
             │ Infrastructure                                   │
             │  OpenAI/AIProviderFactory ──► IChatClient        │
             │  OpenAI/ChatProviderAdapterResolver              │
             │  Agent/ClientToolBroker ──► ClientToolProxy      │
             │  Agent/WebSearchTool, GetCurrentTimeTool         │
             │  PersistenceLayer/ConversationTurnWriter         │
             │  PersistenceLayer/PostgreSQL/*                   │
             └──────────────────────────────────────────────────┘
```

依赖方向**单向向下**，唯一的反向点是 Domain 常量 `ConversationAgents.Default` 被 Application 的
`TurnPolicy` 引用——这是刻意的：**归属是领域概念，策略是应用概念**，策略读归属，不能反过来。

三处 Polyfill 式装配（都在 `WebApi/Extensions/`）：

- `ApplicationExtensions.AddUseCases()`：所有 Provider / Tool / Broker / Runner / UseCase / Validator 的注册
- `PresenterExtensions.AddPresenters()`：每个 OutputPort 都指向 Hub 独有的 Presenter 实例
- `MassTransitInfrastructureExtensions.AddInProcessMediator()`：`AddMediator(cfg => cfg.AddConsumers(Application 程序集))`
  ——**UseCase 同时是 `IConsumer<TInput>`，这是进程内调用的物理通道**

---

## 2. 一次 `StreamChat` 的完整时序

```
前端                        ConversationHub                    Application                Infrastructure
 │ invoke StreamChat(cid,prompt) │                                  │                          │
 ├──────────────────────────────►│ Channel.Bounded(64, Wait)        │                          │
 │                               ├── _ = ProduceChatStreamAsync ─────┤（取 ConnectionId 先于返回）│
 │ ◄── ChannelReader 交给传输层 ─┤                                  │                          │
 │                               │ mediator.Send(StartChatTurnInput)│                          │
 │                               ├─────────────────────────────────►│ StartChatTurn            │
 │                               │                                  ├─ Get conversation ──────►│ EF
 │                               │                                  ├─ LastSequence==0 ? 改标题 │
 │                               │                                  ├─ GetSlidingWindow(40) ──►│ Dapper
 │                               │                                  └─ output: 会话+AgentId+Model+消息
 │                               │ presenter.ChatTurn ──────────────┘                          │
 │                               │ IChatTurnRunner.RunAsync(cid, agentId, model, msgs, connId) │
 │                               ├─────────────────────────────────────────────────────────────►│
 │                               │                                  │ Prepare(): 建 client、adapter、工具、裁剪
 │ ◄── turn_started ─────────────┼──────────────────────────────────┤ yield                    │
 │ ◄── thought_start/delta ──────┼──────────────────────────────────┤ TurnStreamReader.ReadAsync
 │ ◄── message_delta ────────────┼──────────────────────────────────┤   ▲ IChatClient 流式 chunk
 │ ◄── usage ────────────────────┼──────────────────────────────────┤   │
 │                               │                                  │ transcript.Calls 非空？
 │ ◄── tool_call ────────────────┼──────────────────────────────────┤ ToolCallExecutor
 │   （前端执行 OPFS 操作）        │                                  │   ├─ 本地工具：AIFunction.InvokeAsync
 │ invoke SubmitToolResult ──────►│ broker.TryComplete ──────────────┤   └─ 前端工具：broker.RequestAsync 等 TCS
 │                               │                                  │ 回填 ChatRole.Tool 消息 → 下一轮
 │ ◄── tool_result ──────────────┼──────────────────────────────────┤
 │ ◄── turn_finished ────────────┼──────────────────────────────────┤
 │                               │ PersistAsync → ConversationTurnWriter（独立 scope）        │
 │ ◄── ConversationsChanged ─────┤ Clients.Caller.SendAsync          │
```

关键点：

- **`StreamChat` 返回的是 `ChannelReader<ChatStreamEvent>`，不是返回值**。SignalR 把每个 item 作为
  `StreamItem` 逐条下发；前端用 `connection.stream(...)` + async iterator 消费。
- **`ConnectionId` 在方法返回前取出**（`Context.ConnectionId` / `ConnectionAborted`），因为后台任务跑的
  时候 Hub 实例已经释放了。
- **有界 channel（64，`FullMode.Wait`）是反压**：模型吐得比网络快时，写端阻塞在 `WriteAsync`，
  上游迭代器就停在那里，不会把整段回复堆进内存。
- **错误也走事件流**：`catch` 里 `ChatErrorTranslator.Translate` → `error` 事件 → `TryComplete()`。
  这样前端不必分辨「SignalR 异常」和「业务失败」两套渲染路径。

---

## 3. chat / agent 的边界：只有三层，且都在一处

### 3.1 归属层——`Conversation.AgentId`

会话**天生带归属**，创建时定死：

```csharp
// CreateConversationInput
AgentId = string.IsNullOrWhiteSpace(agentId) ? ConversationAgents.Default : agentId.Trim();
```

- Chat 前端不传 → `"maf-assistant"`
- Agent 前端传项目 id（`p_xxx`）→ 每个项目一份会话列表

这个值同时是**会话列表的过滤键**、**工具归属的匹配键**、**回合策略的分支键**。
一个字段承担三件事，是这套设计里最省事也最关键的一点。

### 3.2 策略层——`TurnPolicy.For(agentId, maxRounds)`

```csharp
Chat  = new(MaxRounds: 4,     MaxIdleRounds: 0, AllowClientTools: false);
Agent = new(MaxRounds: 12,    MaxIdleRounds: 3, AllowClientTools: true);

For(agentId, maxRounds) =>
    agentId == ConversationAgents.Default
        ? Chat                                            // Chat 忽略前端传值
        : maxRounds is > 0
            ? Agent with { MaxRounds = Math.Min(maxRounds.Value, MaxRoundsCeiling) }
            : Agent;                                      // 没传就按默认 12
```

`maxRounds` 是**每一轮**从前端 `StreamChat` 的第三个参数传下来的，默认 50（设置面板可改），
后端 `MaxRoundsCeiling = 100` 兜底。它属于"这一轮要跑多久"的参数，不属于会话状态，所以不落库、不进 `Conversation`。

三类差异，**且只有这三类**：

| 维度 | Chat | Agent | 为什么不同 |
|---|---|---|---|
| 模型往返轮数 | 4（不接受前端传值） | 前端传，默认 50，上限 100 | Agent 要 list → read → write → 校验，轮数是用户按项目规模自己判断的量 |
| 连续空转闸 | 关 | 3 轮 | Agent 会对着坏工具反复重试，Chat 只会调一次搜索 |
| 前端工具 | **关** | 开 | 纵深防御：连接上就算误注册了文件工具也进不了 prompt |

其余机制（流解析、工具分发、预算裁剪、trace、落库）**Chat 与 Agent 完全共用同一份代码**，
不存在 `if (isAgent)` 的分支。要加差异，只能往 `TurnPolicy` 里加字段——这是 AGENTS.md 里写死的规矩。

### 3.3 执行层——同一个 Runner，不同装配

`ChatTurnRunner.Prepare()` 里三行决定了这一轮的"身份"：

```csharp
var adapter = _adapterResolver.Resolve(config.Endpoint, model);   // provider 差异
var tools   = ResolveTools(connectionId, agentId, policy.AllowClientTools);  // 工具差异
var trimmed = TrimToBudget(BuildMessages(messages), adapter.InputTokenBudget, ...);  // 预算差异
```

`RunAsync` 的签名里 `agentId` 和 `connectionId` 是并列的两个维度，缺一不可：

- `agentId` 决定**归属**（哪些工具、什么策略）
- `connectionId` 决定**执行位置**（哪个标签页的文件系统）

同一用户两个标签页、同一条 SignalR 连接里既有 Chat 又有 Agent 的情况，靠这两个值的**笛卡尔积**区分，
而不是靠 userId 猜。

---

## 4. 工具注入：五道闸

工具的来源只有两个：`IEnumerable<IChatTool>`（DI 注册的服务端工具）和 `IClientToolBroker.Resolve()`（前端上报的）。
要进 prompt，必须依次通过：

| # | 闸门 | 位置 | 放行条件 | 挡住什么 |
|---|---|---|---|---|
| 1 | DI 白名单 | `AddUseCases` | 只在组合根显式注册 | 任何没被显式登记的工具 |
| 2 | 可用性 | `IChatTool.IsAvailable` | 每轮现算（如搜索未配置 → false） | 模型看得见却调不动 |
| 3 | 声明合规 | `ClientToolBroker.Register` | `agentId` 非空、名字 `^[a-zA-Z][a-zA-Z0-9_-]{0,63}$`、描述非空 ≤1024、`parameters.type=="object"`、≤16 个 | 让客户端往 prompt 里写任意内容 |
| 4 | 归属一致 | `ClientToolBroker.Resolve` | `entry.AgentId == 会话.AgentId`（Ordinal） | 跨项目/跨应用串工具 |
| 5 | 策略开关 | `TurnPolicy.AllowClientTools` | Chat 恒 false | Chat 会话被注入文件工具 |

第 3 道里 `IsObjectSchema` 是个容易踩的点：只判 `ValueKind == Object` 不够，`{"type":"string"}`
本身也是 object，模型拿到会直接 400。

**执行期还有两道兜底**（不是闸门，是止损）：

- 工具名幻觉 → `ToolCallExecutor` 返回一条 failed 结果（"没有名为 X 的工具，请改用已提供的工具"），
  不抛异常。抛了就是把一次模型小失误升级成用户可见故障。
- 结果超长 → 8000 字符截断。一次 `rg` 就能吐几十万字符，不截断会把上下文和账单一起打爆。

**分发按类型，不按名字**：

```csharp
if (tool is IClientTool clientTool) → InvokeAsync(callId, args)   // 转发到浏览器
else if (tool.Definition is AIFunction f) → f.InvokeAsync(args)    // 本地直接调
else → 定义不可调用
```

`IChatTool.Definition` 只放宽到 `AITool` 而不是 `AIFunction`，就是这条分发的类型基础。

---

## 5. 模型输出流：从 chunk 到前端事件

### 5.1 解析（`TurnStreamReader`）

`IChatClient.GetStreamingResponseAsync` 每个 `AIUpdate` 的 `Contents` 有四种需要区别对待的载荷：

| 载荷 | 处理 | 产出事件 |
|---|---|---|
| `TextReasoningContent` | 原对象存进 `transcript.Reasoning`，累积到 `StringBuilder` | `thought_start` / `thought_delta` |
| `FunctionCallContent` | 只存进 `transcript.Calls`，**不立刻执行** | 无（等这一轮流结束） |
| `UsageContent` | 记 `RoundUsage`，流末尾累加到总 usage | `usage`（带 `round`） |
| `update.Text` | 累积到 `Answer` | `message_delta` |

顺序上「先读完这一轮，再执行工具」是刻意的：模型可能在同一轮里并发请求多个工具，
流还没结束就执行会让 trace 顺序和 token 计数都对不上。

### 5.2 事件契约（`ChatStreamEvent` / `ChatEventNames`）

| event | 载荷 | 前端用途 |
|---|---|---|
| `turn_started` | model / estimatedInputTokens / budgetTokens / droppedMessages | trace 头、上下文占用 |
| `thought_start` / `thought_delta` | content | 思考过程（可折叠） |
| `message_delta` | content | 正文增量 |
| `tool_call` | toolCallId / toolName / args | **触发前端执行** |
| `tool_result` | toolCallId / result / durationMs / failed | 工具步骤收尾 |
| `usage` | round / 四类 token | 计费与「贵在第几轮」 |
| `turn_finished` | durationMs | 收尾 |
| `error` | code / message | 失败态（`code` 供 i18n，`message` 是兜底文案） |

全部字段用 `JsonIgnoreCondition.WhenWritingNull`，线上就是 `{"event":"tool_call","toolName":"write_file",...}`
这种形状——不为空字段付带宽，前端也不需要判 `undefined` 之外的语义。

### 5.3 跨 yield 的状态：`TurnTranscript`

迭代器方法不能带 `out`/`ref`，所以「本轮请求了哪些工具」「思考块」「已累积的用量」必须挂在引用对象上。
约束是**只存状态、不做判断**：轮数上限、预算、截断策略全留在 `ChatTurnRunner`，
`TurnTranscript` 可以被单测直接 new 出来。

`BeginRound()` 清 `Calls`/`Reasoning`/`RoundUsage`/计数器，但**保留 `Messages`**——
工具结果是要跨轮累积进上下文的。

### 5.4 上下文裁剪（`ChatContextWindow`）

按 **user 消息切组**，整组丢：一条 `tool` 消息脱离它的 `function_call` 之后，端点直接 400。
永远保留最后一组（本轮提问 + 它的工具往返）；单组本身超预算时不牺牲，由调用方拒绝这一轮。

`TokenEstimator` 没引 tokenizer：CJK 按 1 token、其余按 1/3 估，**系统性偏高**——
宁可早丢几条历史，也不能低估之后被端点用 `context_length` 打回来。

### 5.5 落库（`PersistAsync` → `ConversationTurnWriter`）

- 写两张表：`Conversations`（标题/AgentId/ModelId/LastSequence）+ `ConversationItems`（user 一条、assistant 一条）
- assistant 的 `ContentJson` 里带 `steps`（`ChatTraceStep` 数组），重开会话可原样回放
- token 用量落在 `ConversationItems` 的四个可空列上
- **`ConversationTurnWriter` 自己开 scope**（`IServiceScopeFactory`），因为它在回合结束后跑，
  不能依赖 Hub 那次调用的 scope
- 落库失败只 `LogWarning`：回复已经流给用户了，不该因为写库把整轮变成错误

---

## 6. 文件级依赖矩阵

### Application/Agent

| 文件 | 依赖（注入） | 被谁用 |
|---|---|---|
| `ChatTurnRunner.cs` | `IAPIProviderFactory` `IAiProviderSettings` `IConversationTurnWriter` `IChatProviderAdapterResolver` `IEnumerable<IChatTool>` `IClientToolBroker` | `ConversationHub`（经 `IChatTurnRunner`） |
| `Turns/TurnPolicy.cs` | `Domain.Conversations.ConversationAgents` | `ChatTurnRunner`、`TurnPolicyTests` |
| `Turns/TurnStreamReader.cs` | `IChatClient` `ChatOptions` `TurnTranscript` `ChatStreamEvents` | `ChatTurnRunner` |
| `Turns/ToolCallExecutor.cs` | `IChatTool` / `IClientTool` `TurnTranscript` `ChatTraceStep` | `ChatTurnRunner` |
| `Turns/TurnTranscript.cs` | `ChatMessage` `FunctionCallContent` `TokenUsage` | 上面三个 |
| `ChatContextWindow.cs` | `TokenEstimator` | `ChatTurnRunner` |
| `IChatProviderAdapter.cs` | 无 | `ChatTurnRunner`、`ChatProviderAdapterResolver` |
| `IClientToolBroker.cs` | `JsonElement` | `ChatTurnRunner`、`ClientToolBroker`、`ConversationHub` |

### 接口 → 实现

| 接口 | 实现 | 生命周期 |
|---|---|---|
| `IChatTurnRunner` | `ChatTurnRunner` | Scoped |
| `IClientToolBroker` | `ClientToolBroker` | **Singleton**（连接状态不能挂 Hub） |
| `IAPIProviderFactory` | `AIProviderFactory` | Singleton（静态共享 `HttpClient`） |
| `IAiProviderSettings` / `ISearchProviderSettings` | `AiProviderSettings` / `SearchProviderSettings` | Singleton（内存中的当前配置） |
| `IChatProviderAdapterResolver` | `ChatProviderAdapterResolver` | Singleton（无状态） |
| `IConversationTurnWriter` | `ConversationTurnWriter` | Singleton（内部自开 scope） |
| `IChatTool` | `GetCurrentTimeTool`、`WebSearchTool`、`ClientToolProxy`（运行时造） | Singleton / 每连接 |
| `IUseCase<TInput>` | 各 UseCase | Scoped |
| `ConversationHubPresenter` | 自身 + 5 个 OutputPort 的转发 | **Scoped**（Hub 每次调用一个 scope） |

`IScopedMediator` 只负责「进程内分发 + 同一个 scope 内解析 consumer」，
所以 Hub 拿到的 Presenter 和 UseCase 注入的 OutputPort 是同一实例——这是 `CreateConversation`
能直接 `_presenter.Created` 的原因。

### WebApi

| 文件 | 依赖 |
|---|---|
| `ConversationHub.cs` | `IScopedMediator` `IConversationReadRepository` `IChatTurnRunner` `IClientToolBroker` `ConversationHubPresenter` `ChatErrorTranslator` |
| `ConversationHubPresenter.cs` | 5 个 `I*OutputPort` |
| `ChatErrorTranslator.cs` | `ClientResultException` `DbException` `AiProviderNotConfiguredException` `InputValidationException` `HubException` |
| `Program.cs` | 上述所有 `Add*` 扩展 |

---

## 7. 必须守住的不变量

| # | 不变量 | 破坏后的表现 |
|---|---|---|
| 1 | `callId` 原样透传（模型给的 → 前端 → `FunctionResultContent`） | 下一轮端点 400 |
| 2 | 每条 `Tool` 消息必须对应一条 `FunctionCallContent` | 端点 400 |
| 3 | 需要回填思考块的 provider 必须用**原始对象**回填 | 丢 `ProtectedData` → 400 |
| 4 | 裁剪按组，不拆散 call/result | 端点 400 |
| 5 | 预算超限直接拒发，不"尽力发" | 超额计费 + 端点报错 |
| 6 | 前端工具结果无论成败都要回 | 后端等到 90s 超时，模型以为调用没发生 |
| 7 | `SubmitToolResult` 找不到 pending 返回 `false`，不抛 | 一次正常竞态被升级成用户可见故障 |
| 8 | 断连必须 `Unregister(connectionId)` | 等结果的调用挂到超时 |

第 7 条是前几轮修过的：重连换 `ConnectionId`、回合被取消、超时之后再回填，都是正常竞态。

---

## 8. 边界瑕疵（8.2 已修）

### 8.1 `error` 之后还会发 `turn_finished`，chat 前端会把失败覆盖成完成

`ChatTurnRunner.RunRoundsAsync` 的三条中止路径（`context_budget_exceeded`、`tool_stuck`、
`tool_round_limit_reached`）都是 `yield return Error(...)` + `yield break`，控制权回到 `RunAsync`
后无条件执行：

```csharp
yield return ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds);
```

而 chat 的 store 是**无条件赋值**：

```ts
case 'turn_finished': message.phase = 'finished'; break   // chatStore.ts:263
case 'error':         message.phase = 'error';    break   // chatStore.ts:269
```

结果：用户看到气泡从失败态翻成完成态，但内容只有半截。agent 端因为 `error` 直接 `throw` 而不受影响。

两种修法，取舍不同：

- **服务端**：`RunAsync` 里区分「正常结束」和「异常中止」，中止时不发 `turn_finished`。
  语义更干净（`turn_finished` 就是"成功结束"），但要改前端对"没有 finished 的流"的处理。
- **前端**：`turn_finished` 时若 `phase === 'error'` 就不覆盖。改动最小，但契约上仍是"两个终态都发了"。

### 8.2 Chat 的假设漏进了共享代码（已修）

原来是两处硬编码：

```csharp
"chat"                                              // ChatTurnRunner.PersistAsync，agent 会话也记成 chat
entityFactory.NewConversation(title, "maf-assistant", ...)   // ConversationTurnWriter，会话行缺失时的兜底
```

会话行正常情况下一定存在（`CreateConversation` 先建），所以第二条只在异常路径上触发；
但一旦触发，agent 会话就变成 chat 归属——**下一次回合会换策略、换工具集**，表现是「Agent 突然不能写文件了」。

根因是「这一轮属于哪个 agent」在落库路径上断了：`ChatTurnRecord` 里只有 `Source`（写死 `"chat"`），
没有 `AgentId`。修法是把归属当事实透传，而不是在持久化层猜：

```csharp
public sealed record ChatTurnRecord(
    Guid ConversationId,
    string AgentId,      // 取代原来的 string Source
    string ModelId,
    string? Endpoint,
    ...);
```

- `ChatTurnRunner.PersistAsync` 增加 `agentId` 参数，直接来自 `RunAsync` 的入参（同一个值已经决定策略和工具集，不再有第二个来源）。
- `ConversationTurnWriter` 补建会话行时用 `turn.AgentId`，只有真的为空才退回 `ConversationAgents.Default`；
  metadata 也从 `{ endpoint, source }` 改成 `{ endpoint, agentId }`（`source` 没有任何消费方）。
- `PostgreSQL/Conversation` 构造函数里重复的 `"maf-assistant"` 字面量收敛到 `ConversationAgents.Default`。

这样 agent 会话在任何路径上都不会被降级成 chat 归属。

### 8.3 历史里只有文本，工具往返不留痕

`BuildMessages` 只把 `ChatTurnMessage(Role, Text, Attachments)` 转成 `user` / `assistant`；
历史回合的 tool 调用与结果**没有回放进上下文**（只在 `steps` 里给 UI 回放用）。

图片也走同一条路：本轮提问的 `Attachments` 会被解码成 `DataContent` 拼进那条 user 消息，
但**历史回合的图片不回放**——字节不落库（`ContentJson` 只留 `{name, mediaType, size}`），
重开会话时前端显示的是占位。想留图就得把字节存进库或对象存储，那是另一笔账。

工具产出的图片（截图）是个例外：它在**同一轮内**补成一条带 image content 的 user 消息，
因为 `FunctionResultContent` 装不了图片，而模型必须当轮就看见。

这是有意的取舍（省 token、避免重放有副作用的工具结果），代价是：用户在同一条会话里说
「刚才那个文件再加一段」，模型并不知道上一轮已经写过它，只能重新 `read_file`。
如果这个体验不可接受，正确做法不是把 tool 消息塞回去，而是给 assistant 的历史消息附一行
"上轮改动过：a.md"，其余靠模型自己读。

---

## 9. 一句话总结

**归属（AgentId）决定一切，策略（TurnPolicy）只描述差异，机制（Reader/Executor/Transcript）完全共用；
工具的注入由五道闸控制，最后一道兜底是"模型幻觉的工具名只回失败结果、不抛异常"；
模型输出先按载荷类型拆成九种事件，再经有界 channel 反压后逐条下发给前端。**
