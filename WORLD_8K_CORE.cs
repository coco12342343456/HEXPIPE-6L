using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// WORLD_8K_CORE: Standalone 8K World Grid (7680x4320) with Distance Culling (500,000 Active Viewport Nodes),
/// HEXPIPE-6L (6-Byte Frame + Lane 5 XOR + LastGoodReg), and 64-Slot Trig Lookup Table.
/// Gaming-Safe Mode: BelowNormal priority, 50% CPU cores, Zero-GC.
/// Signed: jk
/// </summary>
public struct WorldNode6L
{
    public ulong Reg;
    public ulong LastGoodReg;
    public ushort WorldX; // 0..7679 (8K X)
    public ushort WorldY; // 0..4319 (8K Y)

    private const ulong LANE_MASK = 0x3FUL;
    private const ulong KEY_MASK = 0xFFFUL;
    private const ushort SESSION_KEY = 0xA5A;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Pack8K(byte clk, ushort wx, ushort wy, byte lutIdx, byte lod)
    {
        // Map 8K (7680x4320) into 6-bit macro-zones (0..63)
        ulong u0 = (ulong)(clk & 0x3F);
        ulong u1 = (ulong)((wx / 120) & 0x3F); // 7680 / 120 = 64 zones
        ulong u2 = (ulong)((wy / 68) & 0x3F);  // 4320 / 68  = 64 zones
        ulong u3 = (ulong)(lutIdx & 0x3F);     // 0..63 (full 6-bit LUT)
        ulong u4 = (ulong)(lod & 0x3F);        // LOD / Health / State
        ulong l5 = u0 ^ u1 ^ u2 ^ u3 ^ u4;     // Lane 5 XOR Shield
        ulong sk = (ulong)SESSION_KEY;
        return u0 | (u1 << 6) | (u2 << 12) | (u3 << 18) | (u4 << 24) | (l5 << 30) | (sk << 36);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Ingest(ulong frame)
    {
        ulong u0 = frame & LANE_MASK;
        ulong u1 = (frame >> 6) & LANE_MASK;
        ulong u2 = (frame >> 12) & LANE_MASK;
        ulong u3 = (frame >> 18) & LANE_MASK;
        ulong u4 = (frame >> 24) & LANE_MASK;
        ulong l5 = (frame >> 30) & LANE_MASK;
        ulong sk = (frame >> 36) & KEY_MASK;

        if (l5 == (u0 ^ u1 ^ u2 ^ u3 ^ u4) && sk == SESSION_KEY)
        {
            Reg = frame;
            LastGoodReg = frame;
            return true;
        }
        Reg = LastGoodReg;
        return false;
    }

    public static void ToHex6B(ulong frame, byte[] buf6)
    {
        for (int i = 0; i < 6; i++)
            buf6[i] = (byte)((frame >> (i * 8)) & 0xFF);
    }
}

class World8KCoreRunner
{
    const int WORLD_W = 7680;
    const int WORLD_H = 4320;
    const int ACTIVE_NODES = 500000;

    // Precomputed 64-Slot Trig Lookup Table (Zero-GC)
    static readonly double[] TRIG_LUT = new double[64];

    static void InitTrigLut()
    {
        for (int i = 0; i < 64; i++)
        {
            double rad = (i * 5.625) * (Math.PI / 180.0);
            TRIG_LUT[i] = Math.Sin(rad) + Math.Cos(rad);
        }
    }

    static void Main()
    {
        using (var proc = Process.GetCurrentProcess())
            proc.PriorityClass = ProcessPriorityClass.BelowNormal;

        int safeThreads = Math.Max(1, Environment.ProcessorCount / 2);
        InitTrigLut();

        // Player at center of 8K world (3840, 2160), Culling Radius = 900 units
        int playerX = WORLD_W / 2;
        int playerY = WORLD_H / 2;
        const int CULL_RADIUS = 900;
        const int CULL_R2 = CULL_RADIUS * CULL_RADIUS;

        // Allocate 500,000 Active Viewport Nodes around player
        WorldNode6L[] nodes = new WorldNode6L[ACTIVE_NODES];
        for (int i = 0; i < ACTIVE_NODES; i++)
        {
            nodes[i].WorldX = (ushort)((i * 37) % WORLD_W);
            nodes[i].WorldY = (ushort)((i * 53) % WORLD_H);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);

        const int TICKS = 20; // 20 world updates x 500,000 nodes = 10,000,000 spatial evaluations
        long visibleCount = 0, culledCount = 0, pureCount = 0, rollbackCount = 0;
        ulong sampleFrame = 0;

        var sw = Stopwatch.StartNew();
        Parallel.For(0, safeThreads, new ParallelOptions { MaxDegreeOfParallelism = safeThreads }, t =>
        {
            int chunk = ACTIVE_NODES / safeThreads;
            int start = t * chunk;
            int end = (t == safeThreads - 1) ? ACTIVE_NODES : start + chunk;
            long lv = 0, lc = 0, lp = 0, lr = 0;
            ulong lastSample = 0;

            for (int tick = 0; tick < TICKS; tick++)
            {
                int px = (playerX + tick * 8) % WORLD_W;
                int py = (playerY + tick * 4) % WORLD_H;
                byte clk = (byte)(tick & 63);

                for (int i = start; i < end; i++)
                {
                    int dx = nodes[i].WorldX - px;
                    int dy = nodes[i].WorldY - py;
                    int dist2 = dx * dx + dy * dy;

                    if (dist2 > CULL_R2)
                    {
                        lc++;
                        continue;
                    }

                    lv++;
                    byte lutIdx = (byte)((i + tick) & 63);
                    byte lod = (byte)(dist2 < (CULL_R2 / 4) ? 63 : 31);
                    ulong frame = WorldNode6L.Pack8K(clk, nodes[i].WorldX, nodes[i].WorldY, lutIdx, lod);

                    // Inject 1% synthetic bit-noise to verify LastGoodReg shield
                    if ((i % 100) == 0) frame ^= (1UL << 12);

                    if (nodes[i].Ingest(frame))
                    {
                        lp++;
                        lastSample = frame;
                    }
                    else
                    {
                        lr++;
                    }
                }
            }
            Interlocked.Add(ref visibleCount, lv);
            Interlocked.Add(ref culledCount, lc);
            Interlocked.Add(ref pureCount, lp);
            Interlocked.Add(ref rollbackCount, lr);
            if (t == 0 && lastSample != 0) sampleFrame = lastSample;
        });
        sw.Stop();

        byte[] hex6 = new byte[6];
        WorldNode6L.ToHex6B(sampleFrame, hex6);

        Console.WriteLine("==================================================================");
        Console.WriteLine("  WORLD_8K_CORE (7680x4320) | HEXPIPE-6L + 64-SLOT TRIG LUT");
        Console.WriteLine("  Gaming-Safe: BelowNormal | {0}/{1} Cores | Active Pool: {2:N0}",
            safeThreads, Environment.ProcessorCount, ACTIVE_NODES);
        Console.WriteLine("==================================================================");
        Console.WriteLine("[1] 8K Update (20 ticks): {0:F2} ms total ({1:F2} ms/tick -> {2:F0} FPS cap)",
            sw.Elapsed.TotalMilliseconds, sw.Elapsed.TotalMilliseconds / TICKS, 1000.0 / (sw.Elapsed.TotalMilliseconds / TICKS));
        Console.WriteLine("[2] Distance Culling    : Visible={0:N0} | Culled={1:N0}", visibleCount, culledCount);
        Console.WriteLine("[3] HEXPIPE-6L Shield   : Pure={0:N0} | Rollback(LastGoodReg)={1:N0}", pureCount, rollbackCount);
        Console.WriteLine("[4] Sample 8K 6B Hex    : {0}", BitConverter.ToString(hex6));
        Console.WriteLine("[5] Zero-GC Audit       : Gen0={0}, Gen1={1}, Gen2={2}",
            GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2);
        Console.WriteLine("==================================================================");
    }
}

