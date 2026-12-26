# 更新记录

## 0.9.1-dev

- 自由多边形的四个极值点支持截面图、机库拖动和坐标输入。移动端点后的轮廓需要 0.9.1 或更新版本读取。

## 0.9.0

- 新增 `loftforge/1` JSON 机身轮廓格式，并附 [API 文档](docs/API.md)、[JSON Schema](docs/loftforge.schema.json) 和 [示例](docs/example.json)。
- 机库截面编辑器可导出草稿为 JSON，或粘贴外部 JSON 载入可撤销的草稿。确认后点击「应用到零件」才会写入零件。
- 提供 `LoftForgeApi.TryCompile`、`TryExport` 和零件实例上的 `TryPreviewJson`。后者必须在 Unity 主线程调用。
- 源码采用 Apache License 2.0。已有功能和游戏内验证记录见 [README](README.md) 与 [docs](docs/)。
