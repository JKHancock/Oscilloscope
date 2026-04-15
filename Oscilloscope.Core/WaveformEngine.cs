namespace Oscilloscope.Core
{

    public unsafe class WaveformEngine
    {
        // 核心渲染方法：只接受原始内存指针和数学参数
        public void Render(IntPtr bufferPtr, int stride, int width, int height,
                           SamplePoint[] data,
                           long minX, long maxX, long minY, long maxY, uint color)
        {
            if (bufferPtr == IntPtr.Zero || data == null || data.Length == 0) return;

            byte* pBase = (byte*)bufferPtr;
            long rangeT = maxX - minX;
            long rangeV = maxY - minY;

            if (rangeT <= 0 || rangeV <= 0)
                return;

            long step = rangeT / width;
            long errorStep = rangeT % width;
            long currentError = 0;
            long currentColStartT = minX;

            int dataIdx = BinarySearchNearest(data, minX);
            long lastY = -1;

            for (int x = 0; x < width; x++)
            {
                long currentColEndT = currentColStartT + step;
                currentError += errorStep;
                if (currentError >= width) { currentColEndT++; currentError -= width; }

                long colMinV = long.MaxValue;
                long colMaxV = long.MinValue;
                int count = 0;
                long lastVInCol = 0;

                while (dataIdx < data.Length && data[dataIdx].Time < currentColEndT)
                {
                    long v = data[dataIdx].Value;
                    if (v < colMinV) colMinV = v;
                    if (v > colMaxV) colMaxV = v;
                    lastVInCol = v;
                    count++;
                    dataIdx++;
                }

                int drawYMin, drawYMax;
                if (count > 0)
                {
                    drawYMin = (int)((height - 1) - (colMaxV - minY) * (height - 1) / rangeV);
                    drawYMax = (int)((height - 1) - (colMinV - minY) * (height - 1) / rangeV);
                    lastVInCol = (int)((height - 1) - (lastVInCol - minY) * (height - 1) / rangeV);
                }
                else if (lastY != -1 && dataIdx < data.Length)
                {
                    long midT = (currentColStartT + currentColEndT) >> 1;
                    var nextP = data[dataIdx];
                    long prevT = currentColStartT - 1;
                    long nextY = (height - 1) - (nextP.Value - minY) * (height - 1) / rangeV;
                    long interY = lastY + (nextY - lastY) * (midT - prevT) / Math.Max(1, nextP.Time - prevT);
                    drawYMin = drawYMax = (int)interY;
                    lastVInCol = interY;
                }
                else
                {
                    currentColStartT = currentColEndT;
                    continue;
                }

                // 1. 获取这一列需要绘制的原始范围（可能超出 0 或 height-1）
                int yTop = lastY == -1 ? drawYMin : (int)Math.Min(lastY, drawYMin);
                int yBottom = lastY == -1 ? drawYMax : (int)Math.Max(lastY, drawYMax);

                // 2. 【核心修复】：判断该线段是否与屏幕完全不相交
                // 如果整根线都在屏幕上方（yBottom < 0）或都在屏幕下方（yTop >= height），直接跳过
                if (yBottom < 0 || yTop >= height)
                {
                    lastY = lastVInCol;
                    currentColStartT = currentColEndT;
                    continue;
                }

                // 3. 执行剪裁：仅将可见部分限制在 [0, height-1] 范围内
                int clippedMin = Math.Max(0, yTop);
                int clippedMax = Math.Min(height - 1, yBottom);

                // 4. 只有合法的线段才进入内存写入循环
                uint* pCol = (uint*)(pBase + x * 4);
                for (int y = clippedMin; y <= clippedMax; y++)
                {
                    *(uint*)((byte*)pCol + y * stride) = color;
                }

                lastY = lastVInCol;
                currentColStartT = currentColEndT;
            }
        }

        public void Clear(IntPtr bufferPtr, int stride, int height)
        {
            byte* pBase = (byte*)bufferPtr;
            for (int y = 0; y < height; y++)
            {
                long* pRow = (long*)(pBase + y * stride);
                int longCount = stride / 8;
                for (int i = 0; i < longCount; i++) pRow[i] = 0;
            }
        }

        public void DrawGrids(IntPtr bufferPtr, int stride, int width, int height)
        {
            byte* pBase = (byte*)bufferPtr;
            uint gridColor = 0xFF333333;
            // 垂直线 (10格)
            for (int i = 1; i < 10; i++)
            {
                int x = i * width / 10;
                uint* pCol = (uint*)(pBase + x * 4);
                for (int y = 0; y < height; y++) if (y % 4 != 0) *(uint*)((byte*)pCol + y * stride) = gridColor;
            }
            // 水平线 (8格)
            for (int i = 1; i < 8; i++)
            {
                int y = i * height / 8;
                uint* pRow = (uint*)(pBase + y * stride);
                for (int x = 0; x < width; x++) if (x % 4 != 0) pRow[x] = gridColor;
            }
        }

        public unsafe void DrawAxes(IntPtr bufferPtr, int stride, int width, int height, uint axisColor)
        {
            if (bufferPtr == IntPtr.Zero) return;
            byte* pBase = (byte*)bufferPtr;

            // --- 1. 绘制垂直坐标轴 (中心时间轴) ---
            int centerX = width / 2;
            uint* pColHead = (uint*)(pBase + centerX * 4);
            for (int y = 0; y < height; y++)
            {
                *(uint*)((byte*)pColHead + y * stride) = axisColor;
            }

            // --- 2. 绘制水平坐标轴 (0V 基准线) ---
            int centerY = height / 2;
            uint* pRowHead = (uint*)(pBase + centerY * stride);
            for (int x = 0; x < width; x++)
            {
                pRowHead[x] = axisColor;
            }
        }

        private int BinarySearchNearest(SamplePoint[] data, long targetTime)
        {
            int low = 0, high = data.Length - 1;
            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (data[mid].Time < targetTime) low = mid + 1;
                else high = mid - 1;
            }
            return low;
        }
    }
}
