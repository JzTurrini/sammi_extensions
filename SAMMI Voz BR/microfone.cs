using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

// Entrega ao reconhecedor o áudio do microfone escolhido (o Microsoft.Speech só abre o padrão do Windows).
public class Microfone : Stream
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Caps { public short mid, pid; public int ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nome; public int formatos; public short canais, res; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Formato { public short tag, canais; public int taxa, bytesSeg; public short bloco, bits, extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Cabecalho { public IntPtr dados; public int tamanho, gravados; public IntPtr usuario; public int flags, loops; public IntPtr prox, res; }

    [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCapsW(IntPtr id, out Caps c, int t);
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int id, ref Formato f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr c, int t);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr c, int t);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
    delegate bool AoFechar(int tipo);
    [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(AoFechar f, bool add);

    const int Pronto = 1, Bloco = 3200, Buffers = 20; // 20 x 100 ms a 16 kHz, 16 bits, mono
    static readonly int TamCab = Marshal.SizeOf(typeof(Cabecalho));
    IntPtr h; readonly IntPtr[] cabs = new IntPtr[Buffers];
    int atual, lidos;
    volatile bool fechado;
    readonly AoFechar aoFechar;

    public static string[] Listar()
    {
        var nomes = new List<string>();
        for (int i = 0; i < waveInGetNumDevs(); i++) { Caps c; waveInGetDevCapsW((IntPtr)i, out c, Marshal.SizeOf(typeof(Caps))); nomes.Add(c.nome); }
        return nomes.ToArray();
    }

    static void Checar(int erro) { if (erro != 0) throw new IOException("O Windows não abriu o microfone (erro " + erro + ")."); }

    public Microfone(int id)
    {
        var f = new Formato { tag = 1, canais = 1, taxa = 16000, bytesSeg = 32000, bloco = 2, bits = 16 };
        Checar(waveInOpen(out h, id, ref f, IntPtr.Zero, IntPtr.Zero, 0));
        for (int i = 0; i < Buffers; i++)
        {
            cabs[i] = Marshal.AllocHGlobal(TamCab);
            Marshal.StructureToPtr(new Cabecalho { dados = Marshal.AllocHGlobal(Bloco), tamanho = Bloco }, cabs[i], false);
            Checar(waveInPrepareHeader(h, cabs[i], TamCab));
            Checar(waveInAddBuffer(h, cabs[i], TamCab));
        }
        Checar(waveInStart(h));
        aoFechar = t => { Dispose(); return false; }; // fechar a janela também solta o microfone
        SetConsoleCtrlHandler(aoFechar, true);
    }

    public override int Read(byte[] destino, int inicio, int qtd)
    {
        int total = 0; var limite = DateTime.UtcNow.AddSeconds(5);
        while (total < qtd && !fechado)
        {
            var c = (Cabecalho)Marshal.PtrToStructure(cabs[atual], typeof(Cabecalho));
            if ((c.flags & Pronto) == 0)
            {
                if (DateTime.UtcNow > limite) return total; // microfone desconectado: encerra o áudio
                System.Threading.Thread.Sleep(10); continue;
            }
            int n = Math.Min(qtd - total, c.gravados - lidos);
            Marshal.Copy(IntPtr.Add(c.dados, lidos), destino, inicio + total, n);
            total += n; lidos += n; limite = DateTime.UtcNow.AddSeconds(5);
            if (lidos >= c.gravados) { lidos = 0; if (waveInAddBuffer(h, cabs[atual], TamCab) != 0) return total; atual = (atual + 1) % Buffers; }
        }
        return total;
    }

    protected override void Dispose(bool d)
    {
        if (fechado) return;
        fechado = true;
        waveInReset(h); waveInClose(h);
        base.Dispose(d);
    }

    public override bool CanRead { get { return true; } }
    public override bool CanSeek { get { return false; } }
    public override bool CanWrite { get { return false; } }
    public override long Length { get { return -1; } }
    public override long Position { get { return 0; } set { } }
    public override long Seek(long o, SeekOrigin s) { return 0; }
    public override void SetLength(long v) { }
    public override void Write(byte[] b, int o, int c) { }
    public override void Flush() { }
}
