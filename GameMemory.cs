using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SnowblindTrainer
{
    internal enum PatchState
    {
        /// <summary>The game's own code is there: the cheat can be used.</summary>
        Original,
        /// <summary>A jump is already there (left over from an earlier trainer session).</summary>
        Hooked,
        /// <summary>Different bytes: a different game version.</summary>
        Unknown,
        /// <summary>Memory couldn't be read yet (game still starting).</summary>
        Unreadable,
    }

    /// <summary>An open handle to Snowblind.SP plus the code-cave patching the cheats use.</summary>
    internal sealed class GameMemory : IDisposable
    {
        public const string ProcessName = "Snowblind.SP";
        private const uint DefaultBase = 0x400000;
        private const int CaveSize = 4096;
        private const int SlotSize = 64;

        private readonly IntPtr handle;
        private IntPtr cave;

        private GameMemory(int processId, IntPtr handle, uint moduleBase)
        {
            ProcessId = processId;
            this.handle = handle;
            ModuleBase = moduleBase;
        }

        public int ProcessId { get; }
        public uint ModuleBase { get; }

        public bool IsAlive => Native.WaitForSingleObject(handle, 0) == Native.WAIT_TIMEOUT;

        /// <summary>Returns null when the game isn't running; <paramref name="error"/> says why it couldn't be opened.</summary>
        public static GameMemory Open(out string error)
        {
            error = null;
            Process[] found = Process.GetProcessesByName(ProcessName);
            try
            {
                if (found.Length == 0)
                    return null;

                Process process = found[0];
                const uint access = Native.PROCESS_VM_OPERATION | Native.PROCESS_VM_READ | Native.PROCESS_VM_WRITE
                                    | Native.PROCESS_QUERY_INFORMATION | Native.SYNCHRONIZE;
                IntPtr h = Native.OpenProcess(access, false, process.Id);
                if (h == IntPtr.Zero)
                {
                    int code = Marshal.GetLastWin32Error();
                    error = code == 5
                        ? "Access denied. Right-click the trainer and run it as administrator."
                        : "Couldn't open the game process (error " + code + ").";
                    return null;
                }

                uint moduleBase = DefaultBase;
                try { moduleBase = U(process.MainModule.BaseAddress); }
                catch { /* module list not ready yet; the Steam build always loads at 0x400000 */ }

                return new GameMemory(process.Id, h, moduleBase);
            }
            finally
            {
                foreach (Process p in found)
                    p.Dispose();
            }
        }

        public PatchState Check(Patch patch)
        {
            byte[] current = Read(Site(patch), patch.Original.Length);
            if (current == null)
                return PatchState.Unreadable;
            if (Same(current, patch.Original))
                return PatchState.Original;
            return current[0] == 0xE9 ? PatchState.Hooked : PatchState.Unknown;
        }

        /// <summary>Writes <paramref name="caveCode"/> into cave slot <paramref name="slot"/> and jumps the game's code there.</summary>
        public bool Hook(Patch patch, byte[] caveCode, int slot, out string error)
        {
            error = null;
            if (cave == IntPtr.Zero)
            {
                cave = Native.VirtualAllocEx(handle, IntPtr.Zero, (UIntPtr)(uint)CaveSize,
                    Native.MEM_COMMIT_RESERVE, Native.PAGE_EXECUTE_READWRITE);
                if (cave == IntPtr.Zero)
                {
                    error = "Couldn't reserve memory inside the game";
                    return false;
                }
            }

            uint site = Site(patch);
            int length = patch.Original.Length;

            // Swapping one cave for another (object colors): put the game's code back first so it
            // never runs a half-written cave.
            if (Check(patch) == PatchState.Hooked && !WriteCode(site, patch.Original))
            {
                error = "Couldn't write to game memory";
                return false;
            }

            uint at = U(cave) + (uint)(slot * SlotSize);
            byte[] code = (byte[])caveCode.Clone();
            WriteRel32(code, code.Length - 4, at + (uint)code.Length, site + (uint)length);
            if (!WriteCode(at, code))
            {
                error = "Couldn't write the cheat code into the game";
                return false;
            }

            byte[] jump = new byte[length];
            jump[0] = 0xE9;
            WriteRel32(jump, 1, site + 5, at);
            for (int i = 5; i < length; i++)
                jump[i] = 0x90;
            if (!WriteCode(site, jump))
            {
                error = "Couldn't write to game memory";
                return false;
            }
            return true;
        }

        public bool Unhook(Patch patch) => WriteCode(Site(patch), patch.Original);

        public void Dispose() => Native.CloseHandle(handle);

        private uint Site(Patch patch) => ModuleBase + patch.Rva;

        private byte[] Read(uint address, int length)
        {
            var buffer = new byte[length];
            return Native.ReadProcessMemory(handle, P(address), buffer, length, out IntPtr read) && read.ToInt32() == length
                ? buffer
                : null;
        }

        private bool WriteCode(uint address, byte[] data)
        {
            IntPtr at = P(address);
            var size = (UIntPtr)(uint)data.Length;
            bool unprotected = Native.VirtualProtectEx(handle, at, size, Native.PAGE_EXECUTE_READWRITE, out uint oldProtect);
            bool ok = Native.WriteProcessMemory(handle, at, data, data.Length, out IntPtr written)
                      && written.ToInt32() == data.Length;
            if (unprotected)
                Native.VirtualProtectEx(handle, at, size, oldProtect, out _);
            Native.FlushInstructionCache(handle, at, size);
            return ok;
        }

        /// <summary>rel32 for a jump whose next instruction is at <paramref name="nextIp"/>. Wraps mod 2^32 like the CPU does.</summary>
        private static void WriteRel32(byte[] buffer, int index, uint nextIp, uint target) =>
            BitConverter.GetBytes(unchecked((int)(target - nextIp))).CopyTo(buffer, index);

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        private static uint U(IntPtr p) => unchecked((uint)p.ToInt32());
        private static IntPtr P(uint address) => new IntPtr(unchecked((int)address));
    }
}
