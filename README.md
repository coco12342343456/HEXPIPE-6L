# HEXPIPE-6L (Public Release)

Zero-GC 48-bit (6-Byte) 6-Lane Bit-Packed Telemetry & Massive Fan-In Core.

## Packet Layout (48 Bits = 6 Bytes)
| Field | Bits | Range | Description |
| :--- | :--- | :--- | :--- |
| `L0` | `0..5` | `0–63` | Clock / Sync |
| `L1` | `6..11` | `0–63` | Lane 1 (e.g. ZoneX) |
| `L2` | `12..17` | `0–63` | Lane 2 (e.g. ZoneY) |
| `L3` | `18..23` | `0–63` | Lane 3 (e.g. State/Action/Slot) |
| `L4` | `24..29` | `0–63` | Lane 4 (e.g. Health/Metric) |
| `L5` | `30..35` | `0–63` | 6-bit XOR Shield (`L0 ^ L1 ^ L2 ^ L3 ^ L4`) |
| `SessionKey` | `36..47` | `0–4095` | User-defined 12-bit Session Key |

## Build & Run (Windows .NET)
```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /out:HexPipe6L.exe HexPipe6L.cs
.\HexPipe6L.exe
```
