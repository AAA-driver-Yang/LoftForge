# LoftForge

**简体中文** · [English](README.en.md)

KSP 1 程序化机身模组，支持截面实时编辑、JSON 几何 API 和 FAR。一个结构零件可编辑多站轮廓、长度和逐段过渡，在机库实时显示草稿，应用后更新网格、碰撞体、挂点和 FAR。

**0.9.1-dev** 提供开口空心、闭合空心和整体油箱三种机身。闭合空心机身沿用内部名称 loftForgeP1StationFuselage，原有 P1 机身会按新壳体模型重算干质量和成本。支持首尾截面独立拖动、2–128 站、0.25–40 m 长度、5 种轴向过渡和 4–32 点自由多边形。截面可独立开启左右或上下对称。点选边可增删点或拖动三次贝塞尔手柄调节曲率。涂装支持切换贴图、色板、RGB 与 HEX。[机库操作与配置](docs/StationEditor.md) · [0.8 机库测试结果](docs/Validation-0.8.md)

![三种机身在 KSP 中的材质预览](docs/Skins.png)

[部件结构与逐边编辑示意图](docs/Parts.svg) · [截面编辑器实机截图](docs/StationEditor.png) · [涂装面板](docs/Paint.png) · [油箱右键菜单](docs/FuelMenu.png)

## 0.9.1 自由多边形端点

截面图和机库的“截面”工具均可拖动上下左右四个端点，也支持直接输入坐标。整体调整宽高请使用“缩放”。移动端点后请使用 0.9.1 或更新版本读取存档和 JSON。

## 0.9.0 机身 JSON API

[中文 API 说明与 AI 提示词](docs/API.md) · [English API guide](docs/API.en.md) · [JSON Schema](docs/loftforge.schema.json) · [示例](docs/example.json)。机库粘贴 JSON 预览，确认后应用。

## 0.8 更新

机库工具按“缩放、倾角、位置、截面、旋转”分开。点环选站后，拖红环或青环改变倾角，拖紫环绕截面法线旋转。按住 Shift 吸附到 5° 的整数倍，按 Esc 取消本次拖动。

修复镜像堆叠放置时两侧机身向同一边弯的问题。即使两件的镜像标记相同，从任一侧修改截面后，外形、挂点和外壁附件也会随各自机身镜像变化。旧飞船中已经错位的附件需先重新贴合。

[倾角实机截图](docs/HangarTilt.png) · [旋转实机截图](docs/HangarRoll.png) · [对称机翼和发动机](docs/Mirror.png) · [验证记录](docs/Validation-0.8.md)

## 0.7 更新

每个站可单独设 X、Z 倾角和绕 Y 的旋转。首尾节点跟随端面，径向附件跟随外壁。机库四个宽高手柄均可拖动。修复同时安装 BDArmory 和 FAR 时提交形状后仍读取旧网格的问题。

[截面倾斜与附件跟随](docs/StationEditor.md) · [实机预览](docs/Angles.png) · [0.7 验证记录](docs/Validation-0.7.md)

## 安装与升级

将包里的 GameData/LoftForge 放入 KSP 的 GameData 目录。建议先备份旧版并替换整个 LoftForge 文件夹，直接覆盖会留下旧的 Parts/Probe/LoftForgeP0.cfg。P0 测试件已移除，旧飞船若使用该件请先在旧版替换。原 P1 机身继续可用，新格式机身不支持退回旧插件编辑。

打开结构分类，放置所需的 LoftForge 机身，右键选“编辑 LoftForge 截面”。油箱在机库右键菜单切换燃料。安装 RealFuels 后由其管理推进剂和可用容积，旧飞船需重新检查燃料配置。可用 FAR 和 ModuleManager 让气动分析读取显示网格。未安装 FAR 时仍可编辑，但没有随形重算的原版阻力立方体。

## 构建与测试

需要 .NET SDK 10 和 .NET Framework 4.7.2 参考程序集。复制 local.props.example 为 local.props，填写 KSP 根目录，或传入 MSBuild 属性 KspDir。

```powershell
dotnet build -c Release
dotnet run --project Tests/LoftForge.GeometryTests.csproj -c Release -- GameData/LoftForge
```

Release 输出至仓库的 GameData/LoftForge/Plugins。构建不会修改游戏安装。local.props、测试副本和 DLL 不进入 Git。

五张贴图存放在 GameData/LoftForge/Textures。重建贴图可在安装了 sharp 的 Node.js 环境中运行 `node tools/build-skins.cjs`。每张图为 2048 × 1024 px 的 DXT1 DDS，含 12 级纹理，左侧四分之三为外壁，右上为端盖和端环，右下为内壁。端盖和侧面独立展开，侧面沿机身长度取整次重复。零件图标采用独立的三站网格。

历史验证记录可查看 [P0](docs/P0-FAR.md)、[早期 P1](docs/P1-Stations.md) 与 [0.2.0](docs/Validation-0.2.md)。

## 许可证

Copyright 2026 AAA-driver-Yang

LoftForge 原创源码和随仓库提供的原创资源采用 [Apache License 2.0](LICENSE)（`Apache-2.0`）。KSP 游戏文件及外部模组仍适用各自的许可；本源码仓库不随附 KSP、FAR 或 RealFuels 的程序集，也不跟踪 LoftForge 的本机构建产物。

文档中的实机截图可能包含 KSP 或第三方模组的画面；这些内容不在 LoftForge 的 Apache-2.0 授权范围内。

版本变化见 [更新记录](CHANGELOG.md)。
