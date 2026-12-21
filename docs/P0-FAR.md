> 早期原型记录。现行操作见 [机库编辑指南](StationEditor.md)，最新测试见 [验证记录](Validation-0.3.md)。

# LoftForge P0：FAR 取形验证

这版是一个可切换外形的结构零件，不是完整截面编辑器。圆筒与鼓形都长 4 m，端面直径 1.25 m、挂点位置和质量保持不变；鼓形中部直径 2.10 m。几何中截面积理论比值约 2.82，不要求 FAR 体素曲线读数精确等于该比值。

## 构建与非游戏测试

```powershell
dotnet build LoftForge.sln -c Release
dotnet run --project Tests/LoftForge.GeometryTests.csproj -c Release
```

构建写入本仓库的 `GameData/LoftForge/Plugins`，不往游戏目录写。使用 .NET SDK 10 跑几何测试；插件仍以 KSP 用的 .NET Framework 4.7.2 为目标。测试同一份网格生成代码，检查封闭、正向绕序、凸性、端面尺寸和体积。

## 游戏内验收（尚未执行）

1. 把本仓库生成的 `GameData/LoftForge` 放到测试安装的 `GameData`，确保不要套两层目录。用 KSP 1.12.5 和目标 FAR 版本测试；本机读取到的 FAR 版本为 0.17.0.0。
2. 在 SPH 用一艘新测试机挂上结构分类的 **LoftForge P0 Fuselage**。打开 FAR 的截面积曲线或体素显示，记录初始圆筒。
3. 保持其余零件、方向和 FAR 分辨率不动，右键选 **Switch LoftForge profile**。外形应变成中部鼓形，FAR 中部截面积应增加；再切回，应恢复。若只有外形变，不能判 FAR 通过。若带多个对称件，检查全部副件。
4. 保存鼓形，退出并重新进入 SPH，重载测试机，确认保存的是鼓形；进入飞行后再次核对外形和 FAR 体素。检查 `KSP.log` 中 `[LoftForge]`：几何刷新日志只说明调用过 FAR，不证明已正确完成体素化。
5. 用无 FAR 的测试实例确认插件仍可加载和切换外形。本版不提供原版 KSP 随外形重算的阻力立方体，也不做复杂凹形碰撞、任意截面编辑或飞行中变形。

如果试飞卡顿，先记机体零件数、物理帧耗时和碰撞体数量；P0 不下性能结论。
