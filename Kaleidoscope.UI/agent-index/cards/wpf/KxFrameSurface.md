---
name: "KxFrameSurface"
kind: "class"
stack: "wpf"
base: "IDisposable"
category: "图像"
aliases: ["高频帧", "视频帧", "实时画面", "frame", "预览"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxFrameSurface.cs"
line: 92
---

# KxFrameSurface

高频帧呈现（复用 WriteableBitmap，低开销），适合相机/视频流。

## 为什么库里这么实现

各宿主此前各自手写"每帧 new BitmapSource"或"自管 WriteableBitmap"， 踩的坑一模一样（AIris V0.1.x / YoloDetector v2.x 双份实现）： · <c>BitmapSource.Create</c> 每帧新建 → 1080P 每帧 ~8MB、5MP 相机每帧 ~20MB 大对象堆分配，GC 频繁 + LOH 碎片 → 画面周期性卡顿； · <c>Imaging.ToBitmapSource</c> 先用 LockBits 请求 32bppArgb 读 24bpp 源， GDI+ 内部做整帧格式转换（5MP 实测 20~40ms/帧），再拷一次进 BitmapSource； · 每帧新 BitmapSource 还会让 Image 重新上传纹理，软件渲染下叠加整窗重绘。 本类把这条链路收敛为"源格式直拷 + 复用位图 + 丢帧"：5MP 24bpp 帧实测约 1~3ms （一次 15MB 内存拷贝），分配量趋近于零。

## 最小用法（摘自源码注释）

```xml
<code>
// VM（UI 线程构造）：
private readonly KxFrameSurface _surface = new KxFrameSurface();
public KxFrameSurface Surface => _surface;              // 可选：暴露给 View/诊断
public BitmapSource FrameImage { get; private set; }     // KxImageStage.FrameSource 绑定源
// 构造里订阅"位图重建"（首帧/分辨率/格式变化时触发，UI 线程）：
_surface.SurfaceChanged += bmp => FrameImage = bmp;      // bmp 为 null = Clear() 回空态
// 帧线程（任意线程）：
_surface.PushFrame(bmpData.Scan0, bmp.Width, bmp.Height, bmpData.Stride,
KxFramePixelFormat.Bgr24);
</code>
XAML 侧仍是 <c>&lt;ui:KxImageStage FrameSource="{Binding FrameImage}"/&gt;</c>——
首帧后 FrameSource 指向复用的 WriteableBitmap，后续原地 WritePixels，WPF 自动刷新，
宿主不要每帧重设 FrameSource（重设只会多触发一轮绑定/空态切换）。
```

## 源码

`WPF/Views/KxFrameSurface.cs:92`
