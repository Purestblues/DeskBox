# DeskBox 开发排期表

## 排期总览

| 优先级 | 状态 | 任务 | 涉及模块 | 记录日期 |
| --- | --- | --- | --- | --- |
| P1 | 已完成 | 桌面文件/快捷方式图标变更自动刷新 | `ShellService`、`BoxManager`、`DeskBoxWindow` | 2026-12-06 |

---

## 任务详情

### [P1] 桌面文件/快捷方式图标变更自动刷新

- **状态**：已完成
- **记录日期**：2026-12-06
- **问题现象**：
  桌面 `.lnk` 快捷方式图标原地变更后（例如与「肥鱼烧香」等整活工具同开，或用户右键手动修改快捷方式图标），DeskBox 格子与桌面画布内仍显示旧图标，需重启 DeskBox 才能恢复。
- **根因定位**：
  1. `src/DeskBox/Services/ShellService.cs`（L18-L52）：`_iconCache` 仅以 `path|pixelSize` 作为缓存键，不感知文件修改，也缺少按路径失效缓存的接口。
  2. `src/DeskBox/Services/BoxManager.cs`（L823-L843）：桌面 `FileSystemWatcher` 仅监听 `FileName | DirectoryName`（`Created / Deleted / Renamed`），未监听 `LastWrite`（`Changed`），也未监听系统 `SHChangeNotify`。
  3. `src/DeskBox/Services/BoxManager.cs`（L1687-L1698）：`TrimMemory()` 清空图标缓存后仅刷新格子窗口，未调用 `RefreshAllDesktopCanvases()`。
- **改动建议**：
  1. 在 `ShellService.cs` 中新增 `InvalidateIcon(string path)` 方法，按路径精准移除缓存（或结合 `LastWriteTimeUtc` 校验），避免全量清缓存引起界面闪烁。
  2. 在 `BoxManager.cs` 中为桌面 `FileSystemWatcher` 增加 `NotifyFilters.LastWrite` 并订阅 `Changed` 事件（配合防抖，优先针对 `.lnk` / `.url`），变更时清理对应路径图标缓存并刷新格子与桌面画布。
  3. 在 `BoxManager.TrimMemory()` 中补上 `RefreshAllDesktopCanvases()`，确保手动释放内存时画布图标同步刷新。
- **验收标准**：
  DeskBox 运行期间修改或还原桌面 `.lnk` 图标后，无需重启即可自动同步格子与桌面画布上的图标，且无明显闪烁或额外内存/CPU 开销。
