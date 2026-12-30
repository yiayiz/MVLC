namespace Mvlc.Services;

/// <summary>运行时调优参数：随布局变化，供 mpv 启动参数使用。</summary>
public static class RuntimeTuning
{
    /// <summary>当前布局可见的格子数（多路同时播放时按此限制每路解码线程数）。</summary>
    public static int VisibleCellCount { get; set; } = 1;
}
