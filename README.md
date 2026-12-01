# 乘潮窗口计算服务（TidalWindow）

沿海引航站深吃水散货船乘潮进港的窗口计算库与命令行工具。给定船舶、航道浅点和各浅点的
潮位预报，解出**口门进入时刻的可行窗口**，并在算不出窗口时明确指出卡在哪个浅点、差多少。

## 物理判据

船经过浅点 *i* 的瞬间，必须满足：

```
海图水深_i + 当时潮高_i(t_i)
  ≥ 静态吃水 + 下坐量(V) + 富余水深UKC(船型, 底质)_i + 波浪余量_i
```

等价为该点对潮位的最低要求（潮高与海图水深同一基准面）：

```
要求潮高_i = 静态吃水 + squat(V) + UKC_i + 波浪余量_i − 海图水深_i
```

到达时刻由航程和航速推出：`t_i = 口门进入时刻 + 航程_i(nmi) / V(kn)`。

### 两个隐藏约束如何落地

1. **船速越快 → 到各浅点越早**：每个浅点先在自己的潮位时间轴上解出
   “潮高 ≥ 要求值”的满足时段，再按 `−航程/航速` 平移到口门时间轴，最后各点求交集。
2. **船速越快 → 船体下坐越多**：默认 Barrass 受限航道公式
   `squat = K·Cb/(1.08−Cb)·(V/30)²`（米，V 单位节，K 为阻塞系数 1.0~2.0）；
   另提供简化平方律 `squat = k·V²`，均实现 `ISquatModel` 可替换。
   航速支持固定值或区间搜索（网格初筛 + 最优点两侧局部细化），
   自动平衡“到得早”和“下坐小”的矛盾，搜索全过程记录在 `SpeedSweep` 里可画曲线。

### 富余水深 UKC

`UkcTable` 按 **船型 × 底质（泥/沙/黏土/岩石）** 查表，默认值是沿海港口常用工程取值，
站里可通过构造参数覆盖；单个浅点也可用 `UkcbOverrideM` 给固定值（底质记为 `Custom`）。
波浪余量按浅点单独配置。

## 插值方法的选择（默认 PCHIP）

潮位预报通常是整点/固定间隔的离散潮高，窗口边界要靠插值求。默认使用
**PCHIP 保形分段三次 Hermite 插值**而不是普通三次样条：

- 普通三次样条在高潮、低潮附近会越过实测峰谷产生**过冲**——等于把不存在的水深算进去，
  对乘潮窗口是直接的搁浅风险；
- PCHIP 按 Fritsch–Carlson 单调性保持条件构造节点导数，单调潮段上插值也单调，
  峰谷不超出实测节点包络，同时保持 C¹ 连续，比线性插值更贴近真实平滑潮形；
- 实现与 SciPy 的 PCHIP 端点处理一致；线性插值保留为可选项（`TideInterpolationMethod.Linear`），
  用于交叉校核。

**绝不外推**：插值器只在潮位序列覆盖范围内求值，超出范围报“数据不足”而不是猜测潮位。

阈值穿越点（窗口边界）通过对分段三次多项式求导找驻点、切出单调子区间后二分求根得到，
相切于潮峰的情况只产生一个边界点。

## 算不出窗口时的三类诊断

| 诊断类型 | 含义 | 报告内容 |
|---|---|---|
| `HardBlockedByTidePeak` | 硬卡点：潮峰都达不到要求潮高 | 点名最严重浅点、缺口米数、潮峰时刻；并列出其他同样不足的点 |
| `TimingConflict` | 各点单独都够深，但满足时段沿航程错开，口门轴上无交集 | 点名第一个把交集压没的浅点及其本地可行时段，提示降速/换潮汛 |
| `InsufficientTideData` | 预计通过时刻超出潮位序列覆盖范围 | 点名浅点与序列覆盖区间，提示延长预报 |

## 工程结构

```
src/TidalWindow.Core            纯计算类库（无基础设施依赖，可直接挂 Web/定时服务）
  Domain/        船舶、浅点、潮位序列等领域模型
  Squat/         ISquatModel、Barrass、简化平方律
  Ukc/           船型×底质富余水深表
  Interpolation/ PCHIP、线性插值、阈值求根
  Calculation/   窗口计算器、航速搜索、区间运算、请求模型
  Results/       窗口结果、逐点约束明细、诊断
src/TidalWindow.Cli             演示 + JSON 文件入口
tests/TidalWindow.Core.Tests    23 个 xUnit 测试
samples/request.sample.json     JSON 请求样例
```

## 使用方式

```bash
dotnet test                                  # 跑全部测试
dotnet run --project src/TidalWindow.Cli     # 内置三个演示场景
dotnet run --project src/TidalWindow.Cli -- json samples/request.sample.json
```

代码里调用：

```csharp
var calculator = new TidalWindowCalculator(
    new BarrassSquatModel(blockageFactor: 1.5),
    new UkcTable(),
    TideInterpolationMethod.Pchip);

var result = calculator.Calculate(new TidalWindowRequest
{
    Vessel = vessel,
    Points = shallowPoints,
    TideSeries = seriesById,
    Speed = new SpeedPlan.Search(MinSpeedKnots: 5, MaxSpeedKnots: 12)
});

if (result.IsFeasible)
{
    foreach (var w in result.EntranceWindows) { /* 调度排船 */ }
    var recommended = result.RecommendedEntranceAt; // 全航段余量最均衡的时刻
}
else
{
    Console.WriteLine(result.Diagnosis!.Message);
}
```

## 上线前需要站里标定/确认的参数

- **UKC 表默认值**是工程惯例占位，必须替换为本港规章规定的船型×底质富余值；
- **Barrass 阻塞系数 K** 与航速指数需按本航道实船观测标定，也可用 `SimpleQuadraticSquatModel`
  代入本港实测的 k 值；
- 窗口边界是“潮高恰好等于要求值”的临界时刻，调度时应另行预留操作时间余量；
- 密度修正（咸淡水）、船体中垂/中拱、单点流速影响未建模，需要时在调用方并入
  吃水或波浪余量，或实现新的 `ISquatModel`。
