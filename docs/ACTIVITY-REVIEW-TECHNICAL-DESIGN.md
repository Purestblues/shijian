# 时见 · 每日回顾技术设计

状态：**待评审**。范围：为[每日回顾与行为洞察](ACTIVITY-REVIEW.md)首期实现明确数据来源、分析口径、持久化和迭代次序。本轮只提交技术方案，不修改客户端、服务端、监视器或浏览器扩展代码。

## 1. 技术结论

1. 沿用现有真实时段和统一实体层的浏览器／网站归属口径，不重新实现屏幕时长算法。
2. 概览按当地日取一个活动树请求，按需展开其子活动与证据；不为首屏加载整月全量来源。
3. 自动识别结果由本地算法按需生成；SQLite 只保存用户修正，不将自动推断永久伪装成原始事实。
4. 旧 `AppSessions` 可以显示应用时间段；旧网站日志只有按整点、按 URL 累计的秒数，不能还原实际网页顺序。暂时按小时汇总显示，补上精确浏览器活跃片段后再展开为网页子活动。
5. 首期分析、习惯和变化由本地确定性逻辑完成。AI、MCP、ACP 与自定义 API 不是首页或个人洞察的依赖。
6. API 与计算器统一使用 IANA 时区、本地午夜和半开 UTC 区间 `[start,end)` 切片。浏览器和网站的去重只由现有 entity 归属实现决定。

## 2. 已核对的架构现状

| 代码现状 | 已验证位置 | 设计影响 |
| --- | --- | --- |
| Windows 前台窗口读取 title，但标题未进入 server 更新请求或应用会话表 | `shijian-monitor-windows/src/app_manager.rs`、`shijian-monitor-windows/src/app_timer.rs`、`shijian-server/src/models/request.rs` | 默认不打开采集；后续要从 monitor 增加数据管道及专门存储 |
| macOS 的 `WindowInfo.title` 存在，但前台 `AppObserver` 构造值为空 | `shijian-monitor-macos/Sources/ShiJianMonitor/Core/Models.swift`、`shijian-monitor-macos/Sources/ShiJianMonitor/System/AppObserver.swift` | 窗口标题平台能力不同；macOS 必须另行评估 Accessibility 权限 |
| Windows 监视器发现前台 HWND 未变会提前返回 | `shijian-monitor-windows/src/app_manager.rs` | 同一窗口标题有变化时需要节流、检测并记变化时间；仅在切应用时送标题会将后续会话错误归到旧标题 |
| `AppSessions` 存应用、UTC 起止与秒数，已建开始和应用＋开始索引 | `shijian-server/src/services/app_timer.rs`、`shijian-server/src/migrations.rs` | 真实应用会话可按日切片；建议增补结束时间区间索引 |
| `/api/data/sessions` 会将 ≤30 秒的同类来源合并，并按窗口裁剪；已有客户端依赖 | `shijian-server/src/services/data.rs`、`ShiJian.Client/Librarys/Api/ShiJianApiClient.cs` | 活动来源需用原始、未合并的 session 查询；不得改变旧 API 口径 |
| 网站记录在 `WebBrowseLogModels` 中按整点＋URL upsert 时长；扩展上报的精确开始时间在服务端被折算到整点；同 URL 重复上报累加 | `shijian-server/src/services/web_data.rs`、`shijian-server/src/migrations.rs`、`shijian-browser-extension/src/core/tracker.ts` | 现有统计记录的整点不是真实页面访问起点；不得将 `整点 + Duration` 伪造为连续活跃区间 |
| 浏览器扩展将同 URL、间隔 0–60 秒的来源合并，并将空档也加入累计时长 | `shijian-browser-extension/src/core/queue.ts` | 精确网页事件阶段需要保存稳定 id 和真实边界，重新审视队列合并语义 |
| Entity 实现 app session 与网站小时日志的求交、扣减、时长封顶与未匹配归属 | `shijian-server/src/services/entity.rs`，特别是 `compute_window_attribution` | 网站活动不可与浏览器 session 直接相加；全部复用同一来源归属器 |
| `HoursLogModels` 按 UTC 小时统计、`DailyLogModels` 汇总日；清除时段清除会话处理与两者不完全一致 | `shijian-server/src/services/app_timer.rs`、`shijian-server/src/services/data.rs` | 统计和日报严禁补造具体会话时间；整合清除与新来源表的事务行为 |
| 数据库通过具名 migration 扩展；快照、恢复、merge 明确逐表导入 | `shijian-server/src/db.rs`、`shijian-server/src/migrations.rs`、`shijian-server/src/services/backup.rs` | 新表需要同步更新 migration、backup manifest、计数、迁移键映射、replace 与 merge |
| Server 已维护当前前台应用／空闲状态 | `shijian-server/src/plugins/current.rs`、`shijian-server/src/pipe.rs` | 已结算 session 是证据；当前活动只能作为独立、非持久化的状态提示 |

## 3. 架构边界

```mermaid
flowchart TD
  A[AppSessions 与可选标题片段] --> S[UTC 区间切片]
  B[网页精确片段或旧小时汇总] --> S
  C[统一 entity 归属] --> S
  S --> N[确定性活动分组器]
  N --> E[用户修正覆盖]
  E --> D[每日活动树 API]
  N --> I[有限窗口的本地分析]
  E --> I
  I --> P[带证据的洞察]
  D --> UI[首页与历史回顾]
  P --> UI
  UI -.按需、单独授权.-> AI[可选 ACP 或 API]
  AI --> UI
```

SQLite 的原始来源始终是事实源。分组器负责派生只读活动树，修正数据明确区别于采集事实。任何模块不得改写原始会话来使它「看起来更像」一条活动。

## 4. 单日与展开 API

建议以单个聚合端点加载首页，时区规则沿用现有 API：

```text
GET /api/activity/day?date=2026-12-12&timezone=Asia%2FShanghai&detail=activities
GET /api/activity/day/{date}/activities/{id}/sources?timezone=...
GET /api/activity/insights?endDate=...&timezone=...&days=7|14|28
PUT /api/activity/day/{date}/edits
POST /api/activity/day/{date}/edits/undo
```

响应字段草案（用于说明不变量，不锁定 DTO 命名）：

```json
{
  "date": "2026-12-12",
  "timezone": "Asia/Shanghai",
  "coverage": {
    "state": "complete|partial|summary_only|none",
    "recordedThrough": "2026-12-12T22:00:00+08:00",
    "reasons": []
  },
  "totals": {
    "classifiedActiveSeconds": 22080,
    "unclassifiedSeconds": 600,
    "estimatedSeconds": 0
  },
  "activitySchemaVersion": 1,
  "activities": [{
    "id": "derived-date-and-first-source-key",
    "start": "2026-12-12T09:20:00+08:00",
    "end": "2026-12-12T11:50:00+08:00",
    "activeSeconds": 8160,
    "gapSeconds": 840,
    "name": "软件开发",
    "category": "开发",
    "classificationSource": "category|user|fallback",
    "editState": "automatic|edited",
    "evidenceCount": 4,
    "children": []
  }],
  "unattributedIntervals": [],
  "generatedAt": "2026-12-12T22:00:00+08:00"
}
```

- `detail=activities` 只取活动树摘要。展开单段时延迟读取来源 ID、显示名、来源类型、起止与秒数；默认不返回窗口标题、完整 URL 或网页标题。
- 一条活动可以跨越没有记录的空白。活动有效时长定义为子活动有效时长之和，空档单列，不计入电脑使用时间。严禁将空档伪装成有效分钟。
- 未分类和未匹配来源不无声丢弃；根据覆盖率分别报告。`none` 表示无可信记录，`summary_only` 表示仅有较粗精度记录，`partial` 表示可识别缺口，`complete` 表示截至某时间具备连续且可核验的采集证据。
- 单日响应不能预载当前日期之后的数据。日期往返使用同一日界，不把未来洞察写进历史简报。按 IANA 当地午夜生成 UTC 日窗，正确区分 23/25 小时 DST 日。
- session 查询应直接查询原始 `AppSessions WHERE EndTime > startUtc AND StartTime < endUtc ORDER BY StartTime, ID`，裁剪跨日区间。不得用以应用名聚合的 `HoursLogModels` 或 `DailyLogModels` 还原会话。
- 活动 ID 由当天及首个来源派生，仅在来源稳定期间有效，不能做永久主键。拆分／合并导致 ID 变更时，用户修正按来源键而非显示 ID 关联，返回 schema version 与 revision。
- 端点不要复制现有原始浏览记录里的完整 URL；如果用户确实需要更详细的浏览记录，继续走单独的记录详情入口，复用其隐私设置。

### 当前活动 overlay

活跃应用由 monitor 约每 5 秒上报，心跳超过 90 秒会判为静默；休眠另有标志。查询可在满足「最新心跳未过期、非 idle、非 sleep」时附加一个**临时、非持久化**活动片段，并以独立 `activeNow` 状态区分，不再重新存入 `AppSessions`。服务不可达、进程异常或空闲时间不补造持续时长。当前状态不是历史确定性事件，只用于当日简报明确展示「截至此时」及「正在进行」。

## 5. 旧记录与精确网页精度

`AppSessions` 适合重建实际应用使用时段；但可能只记录历史可保留部分。旧网页日志在 `LogTime` 整点存储同 URL 的累计秒数，而且现有上报接口会合并同小时同 URL。网站精确片段的区间信息已失去，`/api/entity/hours` 的互斥分摊能给出正确统计量，却不能恢复网页／应用事件的真实先后关系。

| 本地可用的记录 | 可安全表达的内容 | 时间线呈现 |
| --- | --- | --- |
| `AppSessions` 有完整应用时段 | 应用实际开始、结束及使用时长 | 显示应用活动与原始应用来源 |
| `WebBrowseLogModels` | 整点 bucket 中该 URL 汇总秒数，entity 计算出的互斥小时归属 | 明确展示该小时浏览汇总；不与单一 App session 猜测拼接 |
| 只有 `HoursLogModels` | 某应用在 UTC 小时桶的累计秒数，无原始会话边界 | 显示小时汇总与低精度标签，不显示秒级时间线 |
| 只有 `DailyLogModels` | 某应用在日内的累计时间 | 显示日报汇总，不显示活动时序 |
| 采集缺失、删除或无历史证据 | 不存在可靠事实 | 说「暂无可用记录」，不补造活动 |

首期可让应用会话有精确来源、网页仅呈现整点汇总。明确承认不同来源的粒度不同，比伪造统一分钟级时间线更可信。

### 精确网页片段：第二阶段扩展

1. 新表 `WebActivitySegments`：存储 idempotent `SegmentId`、`BrowserRef`、已有 `UrlId`、`StartTime` UTC、时长、schema 和可选的经同意 title 引用。复用现有 URL 外键，不重复保存整串 URL 或窗口标题。唯一索引锁定 `SegmentId`。
2. 扩展在页面活动片段创建稳定 ID，失败队列持久化／重试使用相同 ID。修订队列的同 URL 合并，不能把两段间隙加到有效时长；只有确定连续的同一 tab 活跃时间片才可合并。
3. 浏览器段按半开 UTC 区间切片并映射到本地时间。与浏览器 session 重叠时先使用**现有 entity 归属到各站点的结果**，再将互斥的站点秒数按交集分配给精确访问段。重叠、缺失和超额统一按既有归属规则处理，总时间不得超出原 browser/site budget。
4. 旧统计表、现有 JSON 行为和 URL/hour 唯一键保留。记录新旧数据覆盖范围，按重叠窗去重；新版失效或尚无精确片段的窗口才回退小时数据，并显式报告较低精度。不得静默双计。
5. `UrlId`、站点、浏览器重映射与 merge/import 要参与扩展。以一致性与删改测试证明来源 ID 幂等和跨表时长守恒。

## 6. 本地活动分组器

### 规则契约

输入先被排序、按当地日边界裁剪、用 entity 规则完成网页归属与 browser 重复扣减，再附带稳定来源键、显示名、类别来源、采集时间精度。分组器输出带证据的**只读树**。算法不得写原始记录、改站点／应用分类或从没有的来源猜出真实工作内容。

建议两阶段，规则版本化且彼此独立：

1. **可靠原子片段：** 以可靠 interval 和来源精度为最小事实。unmatched 记录留为 unmatched；小时／日汇总单独建桶，永不与精确片段串成一条精确活动。
2. **子活动：** 同类、同活动窗口里排序分组，保留所有来源。明确的短消息事件可嵌在主要活动中但单独计时、单独展开。未知用途显示工具名或「未分类」，不把常见视频网站自动归类成某种意图。
3. **主活动：** 同一高置信用途附近、无长空档时才合成更大时段。不同类别的有效秒数不跨类吞并；同类占比不足一半或上下文不一致时用「混合活动」或分别陈述。父有效秒数严格等于子秒数之和。
4. **空档和边界：** 子来源端使用真实 UTC 开始、结束；当地日期／DST 由 IANA 半开区间求交。15 分钟建议合并间隔、3 分钟候选短消息阈值必须经真实模拟记录评审，不是现成的事实或用户承诺。睡眠、锁屏或系统空闲确认边界一律不能穿越。
5. **强制不变量：** 时间线稳定排序 `(startUtc, sourceKey)`；一段可计秒只归一个来源活动；所有统计与父子和校验误差应为 0。可识别未归属秒数时明确返回，与分类分钟分别统计。

AI 之后可以理解类别相近程度或压缩已有证据，但不确定的主语义预测只作为标记为推断的可选内容，不能修改基础分类、精确计时或用户覆盖。活动算法版本更新不会改变原始数据。

### 查询与运行开销

- 单日活动一次数据库区间查询＋批量查 app/site/category，再在内存按 UTC 排序。使用既有 entity SQL，不应为每一条 session 单独执行网络或 SQLite 请求。
- 父来源展开惰性请求；首页只取当天树与限长洞察窗口。周洞察通常扫描不超过 28 个本地日；不随日历日期扫描全部历史。
- `O(n log n)` 排序与两次归并对每天数百个来源足够，但须对 10 万以上历史累计、跨日和浏览器重叠使用 fixtures 测 p50/p95 与 `EXPLAIN QUERY PLAN`。`AppSessions` 的 overlap 查询可能不能高效使用单列开始索引；按测量为 `StartTime` 加 `EndTime` 增加辅助复合索引。
- SQLite 单连接写后台要避免首页多个大窗口查询争用。洞察事实与证据批量化，使用轻量日缓存；缓存 key 至少包括日期、时区、算法版本和修正 revision。
- 原型的冷缓存概览 150 ms p95、洞察 300 ms p95 只是待验收的暂定预算，必须用正常机器与低性能机器复测，不能只以设计文档视作性能承诺。

## 7. 只保存用户修正

用户可修改活动名称、这段活动用途、短备注及同日活动的拆分／合并。用途应与全局「应用／站点分类」区分；优先引用现有分类语义，不添加项目、任务、工时单或全局分类规则。

首期请求以 day 及 `expectedRevision` 为并发基准，服务端验证每个来源只归属一个 override slice 后在单一事务内保存，返回重新计算的树和新 revision。建议形状：

```text
PUT  /api/activity/day/{date}/edits  { timezone, expectedRevision, overrides:[...] }
POST /api/activity/day/{date}/edits/undo { timezone, expectedRevision }
```

```sql
CREATE TABLE ActivityEditSets (
    ID INTEGER PRIMARY KEY AUTOINCREMENT,
    LocalDate TEXT NOT NULL,
    TimeZone TEXT NOT NULL,
    AlgorithmVersion INTEGER NOT NULL,
    Revision INTEGER NOT NULL,
    CreatedAt TEXT NOT NULL,
    UNIQUE(LocalDate, TimeZone)
);

CREATE TABLE ActivityEditSlices (
    ID INTEGER PRIMARY KEY AUTOINCREMENT,
    EditSetID INTEGER NOT NULL,
    StartUtc TEXT NOT NULL,
    EndUtc TEXT NOT NULL,
    StableSourceKey TEXT NOT NULL,
    SourceKind TEXT NOT NULL,
    DisplayName TEXT,
    ActivityCategory TEXT,
    Note TEXT,
    UserOverrideMask INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(EditSetID) REFERENCES ActivityEditSets(ID)
);
```

SQL 是概念草案，不是迁移。实现前先确认 source key 对不同 schema／backup 合并的稳定性、跨日 offset、category 身份、空值语义、同段拆分保存和 note 继承。若身份模型未确认，不要创建新表迁移。

- 仅持久化用户明确改动的字段；用户未覆写的自动标题或类别，之后允许在算法升级时重新计算。note 和名称属于个人内容，只留本地且必须可按日期清除。
- merge、split、rename 和 undo 必须保持全部来源一次且仅一次的归属。写入 `expectedRevision` 来避免其他窗口静默覆盖。
- 原始 AppSessions 和网站表永远不回写。改活动分类不改变应用／站点排行或其全局分类。
- 来源被用户删除或过滤规则修改而失效时，显示 stale evidence 与无法映射的条数；保留修正让用户查看、恢复或重新映射。不能偷偷套用到其他日或新活动。
- 备注删除、同一天恢复全部自动识别、类别删除、跨日切片和时区改变，都要明确影响范围。Undo 至少保留 20 条可撤销本机编辑记录，容量和回收策略待确定。

## 8. 可检验洞察与证据

首期只支持一日简报和三类可解释的长期事实，不产出无证据的自然语言建议：

| 洞察 | 使用证据 | 候选门槛 | 精确用语 |
| --- | --- | --- | --- |
| 首次使用时间变化 | 已结束、完整覆盖日的首次可核验应用 session，当地时区时间 | 近 7 日与此前 7 日；同星期配对≥5 对；变化绝对值≥30分钟 | 「最近首次出现电脑记录的时间提前了」；绝不说起床或开工 |
| 周期时段规律 | 完整观测日的活动类别及分段累计秒数 | 至少 5 个完整日、有行为 4 天以上；只说「最近一周」 | 「最近一周有 X 天的下午出现了设计活动」 |
| 活动时间分配变化 | 匹配日／时段的 category seconds、同期有效样本数 | 两个等长窗口，有效使用日各至少 5 天，变化高于待评审的绝对阈值 | 「工作日的下午阅读时间增加了 X」；不说造成其他活动减少 |

完整天数的判定需要信号覆盖，不等于有任意一条 usage；active idle／sleep 过滤、未知分类和 history 保留都要写在证据详情。首页每天至多两条，无可信变化时显示当天简报而不强行给结论。

每条洞察返回：事实描述、窗口定义、本地时区、样本数和有效日数、基线值／当前值／单位、边界排除、支持它的日和 source ID、置信等级、算法版本、最近是否展示过。详情可以跳到对应历史回顾。重复洞察需要趋势幅度真正变化后才能再次突出。

统计计算由代码执行，模型日后只帮助组织用户主动请求的语义材料；绝不声称相关关系是因果。不可推断完成任务、生产力、健康、绩效、意识或情绪。

## 9. 可选标题与隐私

标题捕捉与 AI 发送分别授权。默认关闭。Windows 将来需要区分「进程切换」与「同一 HWND 标题变化」并检测已过滤后的值变化；标题短片段必须与应用 ID 和**真实变化时间**对应，不能复用一个标题覆盖整个程序 session。macOS 在未评估 Accessibility 许可前只提供应用层级活动线索；用户拒绝后无任何破坏性回退。

- 用户单独选中允许应用、保留期限、敏感词规则且预览脱敏效果后才能写入标题片段。标题规则不是保证能发现秘密的隐私防护。
- 原始标题默认不进入普通日志、crash report、WebSocket 活动通知、MCP、ACP 或自定义 API；标题表独立存储、可选展示、能一键停用和清除。
- 禁用 title 必须使未来 API 不再返回旧 title；明确设计关闭时「保留历史数据」或「同时清除历史标题」，不能遗漏已存的资料。
- note、标题和完整 URL 与匿名分类统计分开存放。请求 AI 时默认只发送用户当次授权的最小字段并给发送预览，MCP 采用与自定义 API 相同的数据边界。
- 窗口标题 macOS 权限、过滤方案、OS credential store 和 ACP 身份管理在 Phase 4／5 单独评审，不打包冒充首期功能。

## 10. Migration、清除与备份

现有 `init_db` 会在 pending migrations 前创建数据库文件备份，但备份文件、SQLite WAL checkpoint、应用运行期间数据库池及数据库新 schema 的回滚必须在离线 staging 先验证。

新增每张来源／修正表时显式检查并更新 backup 的 table counts、manifest schema version、导出数据、校验流程、replace、merge key remapping、backup round-trip fixtures 与 app 清除路由。不要假设 SQLite 新表会因为 migration 自动进入自定义 ZIP。

清理应用历史、清除日期区间、全量用户清除、备份恢复、用户合并数据库、窗口标题拒绝权限等场景要在单事务或可回滚快照边界内清除／更新关联 edit slices 和精确 title。空库和现有库都必须可迁移；对只有日汇总的日期不回填 fake session。用户执行删除后，其证据 API 和 AI 可见内容都不得保留已经失去授权的资料。

## 11. 迭代顺序

| 阶段 | 产出 | 主要限制 |
| --- | --- | --- |
| A · 客户端回顾基础 | 单日应用时间线、摘要、历史导航、明确覆盖／缺口状态及多级来源；读路径和来源总时长单测 | 旧网站只显示小时汇总，不伪装浏览事件顺序；不存活动树 |
| B · 洞察 | 有限历史窗口习惯与星期匹配比较、每日证据和 UI 跳转 | 本地可复算、数字由程序给、样本阈值不由 AI 决定 |
| C · 用户修正 | 稳定来源键、edit sets、split／merge、事务、revision、undo、备份和清除闭环 | 数据模型通过独立评审后才写 migration |
| D · 窗口标题 | 分平台 consent、允许名单、脱敏、保留、标题边界事件和删除控件 | 默认关闭；macOS 权限分开评估；任何 title 不进入 AI |
| E · 网页精确片段及 AI | Browser active segment ID、重叠预算分配、旧汇总回退、MCP/ACP/API 单次授权 | 可选择不安装新版扩展／不配置 AI；已有统计仍正确 |

阶段 A 首页 1 个日请求＋1 个有限日期洞察请求；展开活动按需查询来源。概览、分类洞察、手动修正、窗口标题和 AI 不应绑成同一项 release。

## 12. 最低验证矩阵

| 领域 | 必验项目 |
| --- | --- |
| 分组纯逻辑 | 确定性、来源排序、unknown、短消息嵌套、长间隔、父／子分钟恒等、活动与 gap 不重复计数 |
| 统一归属 | browser-session 和 site overlap、超额网页秒数、未匹配、站点排除、合并浏览器、多 tab、合计与 `/api/entity/hours` 相同 |
| 时区 | UTC、本地午夜、跨日、DST 跳过／重复小时；不存在把 DST 日固定切成 24 小时 |
| 覆盖精度 | 精确 app、未结算 app、纯小时数据、纯日报、精确及旧网页混合、睡眠／空闲、无会话 heartbeat |
| 用户修正 | split／相邻 merge／重复提交幂等／Undo／expectedRevision／来源删除 stale／类别或时区变更／全天恢复；任何修正不改变原始排行统计 |
| 安全隐私 | 标题开关默认关闭；屏蔽、删除后 API／日志／MCP／模型无残留；凭据只写 OS credential store |
| 升级与备份 | 空库 install、旧库 migration rollback、WAL snapshot、zip export/import、replace/merge、ID remapping 和清除事务 |
| 性能 | 0/100/10k/100k sessions fixture，日请求 p50/p95、单连接阻塞、query plan、序列化体积、缓存失效正确性 |
| GUI | 空／完整／部分覆盖日、主子原始逐层展开、键盘、历史、屏幕窄宽、黑白主题、loading/error 与内容仍存在的 title-off 状态 |

## 13. 实施前拍板项

- [ ] 首版接受旧网站记录仅按小时汇总展示，不伪装网页时间线。
- [ ] 活动分类复用现有个人分类语义，但一段活动的修正不更改应用／网站默认分类。
- [ ] 合并活动只依据应用类别与透明、经评审的时间边界；不描述任务成果或主观意图。
- [ ] 先实现读路径和证据，后实现修正数据迁移；修正持久化、回滚与删除闭环经评审后再开发。
- [ ] 标题默认关闭；Windows/Mac 分平台采集方案及权限、脱敏、保留和清除策略另行设计。
- [ ] 确认首期「完整数据日」定义与活动窗口阈值后，以其为统一的回归测试 fixture。

## 附录：代码核对入口

PRD/原型：`docs/ACTIVITY-REVIEW.md`、`docs/ACTIVITY-REVIEW.html`。统一实体口径：`docs/ENTITY-MODEL.md`、`shijian-server/src/services/entity.rs`。时间数据及清理：`shijian-server/src/services/data.rs`。迁移与备份：`shijian-server/src/migrations.rs`、`shijian-server/src/db.rs`、`shijian-server/src/services/backup.rs`。窗口检测：`shijian-monitor-windows/src/app_manager.rs`、`shijian-monitor-macos/Sources/ShiJianMonitor/System/AppObserver.swift`。页面精度：`shijian-server/src/services/web_data.rs`、`shijian-browser-extension/src/core/queue.ts`。
