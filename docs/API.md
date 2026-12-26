# LoftForge 机身几何 API v1

**简体中文** · [English](API.en.md)

## 玩家快速开始

1. 把同目录的 loftforge.schema.json 和 example.json 发给 AI，再复制下方提示词。修改现有机身时，先在机库右键选择“编辑 LoftForge 截面”，点“复制 JSON”，把草稿一并发给 AI。
2. 只复制返回的 JSON 对象。在目标 LoftForge 零件编辑器点“粘贴 JSON”。导入会替换整个截面草稿，可撤销。不会执行脚本，也不需要联网或安装 Python。
3. 检查预览、挂点和间隙，点击“应用到零件”。该步骤才会更新对称件、附件、碰撞体和 FAR。若尺寸改变，燃料容量会按原有规则重算。零件类型、壁厚、涂装和燃料选择由玩家控制。

## 可直接发给 AI

> 按附件 LoftForge JSON Schema 生成一个长 8 米的单部件机身，尾部 y=-4，机鼻 y=4，中段宽 1.8 米、高 1.4 米，尾部上翘，使用 9 个截面，过渡用 Smooth。局部 +Y 朝机鼻，−Z 朝上，翘起请用负 z。只输出一个原始 JSON 对象，不要 Markdown、注释、单位后缀或额外字段。format 固定为 loftforge/1。逐站检查 y 严格递增，间距至少 0.02 米，宽高至少 0.05 米。优先用 power 调形，除非明确要求自由多边形，省略 outline。若我提供原始 JSON，保留未要求修改的站和属性。

## 字段约定

根对象包含 format 和 stations。长度用米，角度用度。数值使用十进制 JSON 数字。只接受直接书写的 ASCII 键名和枚举，无反斜线转义。最多 262144 个字符，禁止重复键、额外字段及非有限数。每站必填 y、width、height。详细范围见同目录 Schema。

| 字段 | 说明 |
| --- | --- |
| y | 机身局部轴向位置，2–128 站，首尾差 0.25–40 米，间距至少 0.02 米 |
| width、height | 全宽、全高，分别沿局部 X、Z |
| x、z | 截面中心偏移，默认 0，各 ±6 米 |
| power | 超椭圆指数 1–10，默认 2 为椭圆，越大越接近矩形 |
| tiltX、tiltZ、roll | 默认 0，倾角各 ±65°，绕截面法线旋转 ±180°，变换顺序为 Rz × Rx × Ry |
| transition | 向下一站的过渡，末站忽略。Linear 默认直线，Smooth 连续平滑，EaseIn 起始缓入，EaseOut 末端缓出，EaseBoth 两端缓和 |
| outline | 可选，覆盖指数轮廓。最稳妥的做法是从游戏导出后保留该串 |

自定义轮廓采用引擎原有编码。示例中的 p222211111111 表示四象限各两条边，八条边均为平滑。p 后四位为每象限边数 1–8，接着每条边一位，0 直线、1 平滑、2 外弧、3 内弧。随后以逗号分隔归一化 x,z 坐标对，依次从右端、正 Z 端、左端、负 Z 端开始各段。默认端点为 (1,0)、(0,1)、(-1,0)、(0,-1)。0.9.1 起允许偏移端点，各端点在对应方向须保留正或负极值，每象限内两个坐标分别严格单调，不重复首点。高级 b 编码及旧版裸坐标串建议直接保留。Schema 仅校验结构，站间距、轮廓、相邻截面折叠由插件检查，不保证排除所有自交。

## 工具作者

引用 LoftForge.dll，命名空间 LoftForge。静态接口不需要零件实例。profile 是供插件使用的存档编码，跨工具交换请用 JSON。

```csharp
if (LoftForgeApi.TryCompile(json, out string profile, out string error))
{
    LoftForgeApi.TryExport(profile, out string canonicalJson);
}
```

在 Unity 主线程打开目标零件的截面编辑器后，调用该实例的 TryPreviewJson(json, out string error)。成功返回 true，进入可撤销草稿。失败返回 false。EditorBusy 表示窗口未打开、正在拖动或正在涂装。Required 表示缺失必填字段，UnknownKey 表示键名错误，GapError 表示站间距异常，Fold 表示相邻截面折叠。@ 后为解析位置，从 0 开始。应用仍由玩家确认。

从源码根目录运行离线校验，需 .NET 10 SDK。成功输出存档编码，失败输出错误并返回退出码 1。

```powershell
dotnet run --project Tests -c Release -- --validate docs/example.json
```
