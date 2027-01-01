using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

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

public class Fala { public byte[] Audio; public double Fim; public int Geracao; }

// Separa as falas pelas pausas e guarda em fila. O motor sozinho só fecha uma fala no silêncio total:
// com som de fundo ele chegava a segurar 30 s de áudio antes de responder.
public class Escuta
{
    const int Quadro = 640, Pausa = 15, Maximo = 250, Antes = 15, Minimo = 8; // quadros de 20 ms
    readonly Queue<Fala> fila = new Queue<Fala>();
    readonly List<byte[]> atual = new List<byte[]>();
    readonly bool avisar;
    double pico, fundo = 100, tempo;
    int comVoz, semVoz, analisando, geracao;
    bool falando, descartar;
    public volatile bool Parou, Encerrar;

    public Escuta(bool avisar) { this.avisar = avisar; }

    // Hora do próprio Windows: o .NET Framework erra em 1 hora no fuso da Colúmbia Britânica
    [DllImport("kernel32.dll")] static extern void GetLocalTime([Out] short[] hora);
    public static string Hora() { var h = new short[8]; GetLocalTime(h); return string.Format("{0:00}:{1:00}:{2:00}", h[4], h[5], h[6]); }

    public int Geracao { get { lock (fila) return geracao; } }

    public void Iniciar(Stream audio)
    {
        new Thread(() =>
        {
            var q = new byte[Quadro];
            try { while (audio.Read(q, 0, Quadro) == Quadro) { Entregar(q); q = new byte[Quadro]; } } catch (IOException) { }
            lock (fila) { Parou = true; Fechar(); Monitor.PulseAll(fila); }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
    }

    // Entrada padrão: "clear" esvazia a fila; o fim dela indica que o launcher fechou
    public void OuvirComandos(TextReader entrada)
    {
        new Thread(() =>
        {
            string linha;
            while ((linha = entrada.ReadLine()) != null) if (linha.EndsWith("clear")) Limpar();
            lock (fila) { Encerrar = true; Monitor.PulseAll(fila); }
        }) { IsBackground = true }.Start();
    }

    void Entregar(byte[] q)
    {
        double media = 0, soma = 0;
        for (int i = 0; i < Quadro; i += 2) media += BitConverter.ToInt16(q, i);
        media /= Quadro / 2;
        for (int i = 0; i < Quadro; i += 2) { double v = BitConverter.ToInt16(q, i) - media; soma += v * v; }
        double nivel = Math.Sqrt(soma / (Quadro / 2));
        lock (fila)
        {
            tempo += 0.02;
            pico = Math.Max(nivel, pico * 0.993);        // cai pela metade em 2 s
            fundo = Math.Max(1, Math.Min(nivel, fundo * 1.002)); // sobe devagar, para seguir jogo e música
            bool voz = nivel > Math.Max(12, Math.Max(pico * 0.2, fundo * 3));
            atual.Add(q);
            if (voz) { comVoz++; semVoz = 0; if (comVoz >= 3) falando = true; }
            else { semVoz++; if (!falando) comVoz = 0; }
            if (!falando) { if (atual.Count > Antes) atual.RemoveAt(0); }
            else if (semVoz >= Pausa || atual.Count >= Maximo) Fechar();
        }
    }

    void Fechar()
    {
        if (falando && !descartar && comVoz >= Minimo)
        {
            var audio = new byte[(atual.Count + 40) * Quadro]; // silêncio no fim, para o motor responder logo
            for (int i = 0; i < atual.Count; i++) Buffer.BlockCopy(atual[i], 0, audio, i * Quadro, Quadro);
            Aumentar(audio);
            fila.Enqueue(new Fala { Audio = audio, Fim = tempo, Geracao = geracao });
            Avisar(); Monitor.PulseAll(fila);
        }
        atual.Clear(); falando = descartar = false; comVoz = semVoz = 0;
    }

    // O motor quase não reconhece fala baixa
    static void Aumentar(byte[] audio)
    {
        int maior = 1;
        for (int i = 0; i < audio.Length; i += 2) maior = Math.Max(maior, Math.Abs((int)BitConverter.ToInt16(audio, i)));
        double ganho = Math.Min(40, 20000.0 / maior);
        if (ganho <= 1) return;
        for (int i = 0; i < audio.Length; i += 2)
        {
            short v = (short)(BitConverter.ToInt16(audio, i) * ganho);
            audio[i] = (byte)v; audio[i + 1] = (byte)(v >> 8);
        }
    }

    public Fala Proxima(int espera)
    {
        lock (fila)
        {
            if (analisando > 0) { analisando = 0; Avisar(); }
            if (fila.Count == 0 && !Parou && !Encerrar) Monitor.Wait(fila, espera);
            if (fila.Count == 0) return null;
            analisando = 1;
            return fila.Dequeue();
        }
    }

    public void Limpar()
    {
        lock (fila) { fila.Clear(); geracao++; analisando = 0; descartar = falando; Avisar(); }
    }

    void Avisar() { if (avisar) Console.WriteLine("{\"action\":\"voiceQueue\",\"count\":" + (fila.Count + analisando) + "}"); }
}
