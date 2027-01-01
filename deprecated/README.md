# Deprecated

本目录保留已废弃的旧版实现与资源，仅作参考；不参与编译，也不会被打包进 ModFolder。

- `Entities/DashSeed.cs`：旧版 DashSeed（花瓣环、遮蔽 Occluded、复活、HUD 引用）。
  新版基础版见根目录的 `Entities/DashSeed.cs`。
- `Entities/PetalRing.cs`、`Loenn/entities/PetalRing.lua`：旧版花瓣环。
- `Entities/DashSeedInventoryHUD.cs`：旧版持有队列 HUD。
- `Backdrops/GaussianBlurBackdrop.cs`、`Loenn/effects/GaussianBlur.lua`：旧版高斯模糊背景与面板。
- `Loenn/entities/DashSeed.lua`、`Loenn/lang/en_gb.lang`：旧版面板与语言条目。
- `Graphics/.../DashSeed/numbers.png`、`Graphics/.../particles/petal.png`：旧版 HUD 与花瓣环贴图。

如需恢复某个旧文件，请把它移回原目录并补齐依赖；旧 C# 文件不参与当前的 `ClimbUpHelper.csproj` 编译。