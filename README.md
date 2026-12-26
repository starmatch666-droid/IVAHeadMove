# IVAHeadMove

KSP 1.12.5 轻量零依赖插件，用于**在 IVA 舱内座位内微调视角位置**（上下高度、左右平移、前后凑近），方便点击和操作 MAS/RPM 玻璃座舱 MFD 屏幕。

## 功能特点
- **零漂移视角偏移**：在 `LateUpdate` 中基于座位原始基准位置叠加偏移，不影响鼠标转头、滚轮缩放与 MFD 点击射线。
- **FreeIva 完整兼容**：离座进入 `FreeIva` 自由移动状态时自动让位，回到座位后自动恢复。
- **按座位记忆默认视角**：可一键将当前高度/前后/左右偏移保存为该座舱对应座位的默认位置（写入 `GameData/IVAHeadMove/Settings.cfg`）。
- **中文工具栏面板**：飞行场景右侧工具栏提供蓝色双向箭头按钮，支持滑块微调、`- / +`（5 cm 步进）、3 组快捷姿势（`标准坐姿` / `俯看 MFD` / `平视 HUD`）及 `1.0×–1.6×` 界面缩放。

## 快捷键（仅 IVA 激活且未在输入框打字时生效）
| 操作 | 快捷键 |
| --- | --- |
| 上下高度 (Y) | `PageUp` / `PageDown` 或 `Alt + ↑ / ↓` |
| 左右平移 (X) | `Alt + ← / →` |
| 前后凑近 (Z) | `Alt + PageUp` / `Alt + PageDown` |
| 一键复位 | `Home` |

## 依赖
- 无任何第三方依赖（兼容 FreeIva、MAS、RPM、Reviva）。

## 安装
将 `GameData/IVAHeadMove` 复制到 KSP 安装目录的 `GameData/` 下即可。

## 许可证
[STARM Noncommercial License 1.0](LICENSE)。
