using System.Collections.Generic;

namespace Oscilloscope.Core.Acquire
{
    /// <summary>
    /// 物理传输类型 — 决定 DMA 最大吞吐量
    /// </summary>
    public enum Transport
    {
        Usb,
        SerialPort,
        TcpSocket,
        Pcie,
        Mock
    }

    /// <summary>
    /// 采集通道描述符 — 每个通道有独立的时间基准。
    /// 全局 X 轴是绝对时间，每个采样点自带时间戳。
    /// 不假设匀速采样（DMA 有 bus contention、OS 调度等抖动），
    /// 视窗定位靠二分查找。
    /// </summary>
    public class ChannelDescriptor
    {
        public string Name { get; set; }
        public Transport Transport { get; set; }

        /// <summary>每个采样点的字节大小（含时间戳），由外部硬件决定</summary>
        public int SampleBytes { get; set; }

        /// <summary>传输通道最大吞吐 (S/s)，由物理接口决定（USB/PCIe/Serial...）</summary>
        public long TransportBandwidth { get; set; }

        /// <summary>
        /// 声明采样率 (S/s) — 用户告知本软件外部硬件以什么速率发数据。
        /// 不是控制参数，仅用于缓冲区预分配和带宽计算。
        /// </summary>
        public long DeclaredSampleRate { get; set; }

        /// <summary>实际可达吞吐 = min(声明采样率, 通道带宽)</summary>
        public long EffectiveRate => Math.Min(DeclaredSampleRate, TransportBandwidth);

        // ── 运行时状态（DMA 写入时更新）──────────────

        /// <summary>
        /// DMA 写入的总字节数（只增不减）。
        /// 完整采样点数 = TotalBytesWritten / SampleBytes（整数除法自动截断尾部不完整点）
        /// </summary>
        public long TotalBytesWritten { get; set; }

        /// <summary>已完整写入的采样点数</summary>
        public long ValidSampleCount => TotalBytesWritten / SampleBytes;

        // ── torn read 工具 ────────────────────────────

        /// <summary>
        /// 尾部对齐偏移量 = -(totalBytesWritten % SampleBytes)
        /// </summary>
        public static int TailOffset(long totalBytesWritten, int sampleBytes) =>
            -(int)(totalBytesWritten % sampleBytes);

        /// <summary>从原始字节数计算完整采样点数</summary>
        public static long CompleteSampleCount(long totalBytesWritten, int sampleBytes) =>
            totalBytesWritten / sampleBytes;
    }

    /// <summary>
    /// 渲染管道约束 — 所有通道渲染在同一帧，PCIe/VRAM 是共享资源。
    /// 只需三个量即可算出系统级缩放上限：
    ///   PCIe 带宽、VRAM 总预算、所有通道每点字节之和。
    /// </summary>
    public class RenderPipeConstraint
    {
        /// <summary>
        /// 所有通道 VRAM Staging 总预算 (bytes)。
        /// 典型值：256 MB ~ 2 GB，取决于 GPU 显存预算。
        /// </summary>
        public long TotalVramBudgetBytes { get; set; } = 512L * 1024 * 1024; // 512 MB

        /// <summary>
        /// PCIe 有效带宽 (bytes/s)。
        /// Gen3 x8 ≈ 6.4 GB/s, Gen4 x8 ≈ 12.8 GB/s, Gen4 x16 ≈ 25.6 GB/s。
        /// 实际值通常为理论值的 60~80%。
        /// </summary>
        public long PcieEffectiveBandwidthBps { get; set; } = 8L * 1024 * 1024 * 1024; // 8 GB/s

        /// <summary>
        /// 每帧 PCIe 总预算 (bytes) = 带宽 / 帧率
        /// </summary>
        public long PcieFrameBudgetBytes(double frameRate) =>
            PcieEffectiveBandwidthBps / (long)frameRate;

        /// <summary>
        /// 系统级最大可观测时间窗口 (seconds)。
        ///
        ///   totalThroughput = Σ(effectiveRate_i × sampleBytes_i)  bytes/s
        ///   maxTime = min(PCIE帧预算, VRAM预算) / totalThroughput
        ///
        /// 每通道最大可显示采样点 = maxTime × effectiveRate_i
        /// </summary>
        public double SystemMaxObservableSeconds(long totalThroughputBytesPerSec, double frameRate)
        {
            if (totalThroughputBytesPerSec <= 0) return 0;

            long pcieBudget = PcieFrameBudgetBytes(frameRate);
            long budget = Math.Min(pcieBudget, TotalVramBudgetBytes);

            return (double)budget / totalThroughputBytesPerSec;
        }
    }

    /// <summary>
    /// 采集配置 — 包含所有通道、帧率、录制点数、渲染管道约束。
    /// 启动前计算总内存占用，供用户确认。
    ///
    /// 模型：线性数组录制（非环形缓冲），DMA 顺序写入，
    /// committedCount 保护 torn read，每帧提取视窗切片上传 VRAM。
    /// X 轴 = 采样点序号 (0, 1, 2, ...)，不预设为时间。
    /// </summary>
    public class AcquireConfig
    {
        /// <summary>目标帧率 (fps)</summary>
        public double TargetFrameRate { get; set; } = 60.0;

        /// <summary>
        /// 每通道录制采样点总数。线性数组大小 = RecordingSampleCount × SampleBytes。
        /// 录满即停。
        /// </summary>
        public long RecordingSampleCount { get; set; } = 10_000_000_000L; // 10G 点

        /// <summary>渲染管道硬件约束</summary>
        public RenderPipeConstraint RenderPipe { get; set; } = new();

        /// <summary>所有采集通道</summary>
        public List<ChannelDescriptor> Channels { get; set; } = new();

        // ── 聚合量 ────────────────────────────────────

        /// <summary>
        /// 所有通道总吞吐 = Σ(min(采样率, 通道带宽) × 每点字节) (bytes/s)
        /// </summary>
        public long TotalThroughputBytesPerSec
        {
            get
            {
                long sum = 0;
                foreach (var ch in Channels)
                    sum += ch.EffectiveRate * ch.SampleBytes;
                return sum;
            }
        }

        // ── 内存估算 ──────────────────────────────────

        /// <summary>单个通道的 RAM 线性数组大小 (bytes) = RecordingSampleCount × SampleBytes</summary>
        public long ChannelRamBytes(ChannelDescriptor ch) =>
            RecordingSampleCount * ch.SampleBytes;

        /// <summary>所有通道 RAM 总占用 (bytes)</summary>
        public long TotalRamBytes
        {
            get
            {
                long total = 0;
                foreach (var ch in Channels)
                    total += ChannelRamBytes(ch);
                return total;
            }
        }

        /// <summary>
        /// 系统级最大可观测时间窗口 (seconds)
        /// = min(PCIE帧预算, VRAM预算) / 总吞吐
        /// </summary>
        public double SystemMaxObservableSeconds =>
            RenderPipe.SystemMaxObservableSeconds(TotalThroughputBytesPerSec, TargetFrameRate);

        /// <summary>某通道在最大可观测窗口内的采样点数</summary>
        public long ChannelMaxSamples(ChannelDescriptor ch) =>
            (long)(SystemMaxObservableSeconds * ch.EffectiveRate);

        /// <summary>单个通道 VRAM Staging = maxSamples × SampleBytes</summary>
        public long ChannelVramBytes(ChannelDescriptor ch) =>
            ChannelMaxSamples(ch) * ch.SampleBytes;

        /// <summary>所有通道 VRAM Staging 总占用</summary>
        public long TotalVramBytes
        {
            get
            {
                long total = 0;
                foreach (var ch in Channels)
                    total += ChannelVramBytes(ch);
                return total;
            }
        }

        // ── 格式化显示 ────────────────────────────────

        public string FormatBytes(long bytes) => bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
            < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
            _ => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
        };

        public string FormatCount(long count) => count switch
        {
            < 1_000 => $"{count}",
            < 1_000_000 => $"{count / 1_000.0:F1}K",
            < 1_000_000_000 => $"{count / 1_000_000.0:F1}M",
            < 1_000_000_000_000 => $"{count / 1_000_000_000.0:F2}G",
            _ => $"{count / 1_000_000_000_000.0:F2}T"
        };

        /// <summary>
        /// 生成启动前的内存报告，供用户确认。
        /// </summary>
        public string MemoryReport()
        {
            double maxTime = SystemMaxObservableSeconds;
            long throughput = TotalThroughputBytesPerSec;

            var lines = new List<string>
            {
                $"Frame Rate: {TargetFrameRate} fps | Recording: {FormatCount(RecordingSampleCount)} points/ch",
                $"PCIe Bandwidth: {FormatBytes(RenderPipe.PcieEffectiveBandwidthBps)}/s",
                $"Total Throughput: {FormatBytes(throughput)}/s",
                $"PCIe Frame Budget: {FormatBytes(RenderPipe.PcieFrameBudgetBytes(TargetFrameRate))}",
                $"Max Observable: {maxTime * 1000:F2} ms ({FormatCount((long)(maxTime * 1e9))} ns)",
                ""
            };

            for (int i = 0; i < Channels.Count; i++)
            {
                var ch = Channels[i];
                long ram = ChannelRamBytes(ch);
                long vram = ChannelVramBytes(ch);
                long maxSamples = ChannelMaxSamples(ch);

                lines.Add($"CH{i} [{ch.Name}] {ch.EffectiveRate/1e6:F0} MS/s × {ch.SampleBytes}B");
                lines.Add($"  RAM Linear Array : {FormatBytes(ram)} ({FormatCount(RecordingSampleCount)} points)");
                lines.Add($"  VRAM Staging     : {FormatBytes(vram)} ({FormatCount(maxSamples)} points)");
            }

            lines.Add("");
            lines.Add($"Total RAM  : {FormatBytes(TotalRamBytes)}");
            lines.Add($"Total VRAM : {FormatBytes(TotalVramBytes)}");

            return string.Join("\n", lines);
        }
    }
}
