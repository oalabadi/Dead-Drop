using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

// Tiny Discord Rich Presence client: talks straight to the Discord app on this PC through its
// local pipe (discord-ipc-0..9). No SDK or DLL needed. If Discord isn't running it just keeps
// quietly retrying every few seconds. All the pipe work happens on a background thread.
public sealed class DiscordIpc : IDisposable
{
    private const int OpHandshake = 0;
    private const int OpFrame = 1;
    private const int OpClose = 2;

    private readonly string clientId;
    private readonly int pid;
    private readonly object gate = new object();
    private readonly AutoResetEvent wake = new AutoResetEvent(false);
    private Thread worker;
    private volatile bool running;

    private string pendingActivity;   // json of the activity to send, "null" to clear it
    private bool dirty;

    public bool Connected { get; private set; }
    // Discord's last complaint about something we sent (for debugging), null if none.
    public string LastError { get; private set; }

    public DiscordIpc(string clientId)
    {
        this.clientId = clientId;
        try { pid = System.Diagnostics.Process.GetCurrentProcess().Id; } catch { pid = 0; }
    }

    public void Start()
    {
        if (running) return;
        running = true;
        worker = new Thread(Run) { IsBackground = true, Name = "Discord RPC" };
        worker.Start();
    }

    // activityJson: a Discord activity object, or null to clear the status.
    public void SetActivity(string activityJson)
    {
        lock (gate)
        {
            pendingActivity = activityJson ?? "null";
            dirty = true;
        }
        wake.Set();
    }

    public void Dispose()
    {
        running = false;
        wake.Set();
        try { worker?.Join(500); } catch { }
    }

    // ---------------- background thread ----------------

    private void Run()
    {
        while (running)
        {
            NamedPipeClientStream pipe = null;
            try
            {
                pipe = Connect();
                if (pipe == null) { wake.WaitOne(5000); continue; }

                Write(pipe, OpHandshake, "{\"v\":1,\"client_id\":\"" + clientId + "\"}");
                if (!Read(pipe, out int op, out _) || op == OpClose) { pipe.Dispose(); wake.WaitOne(10000); continue; }
                Connected = true;
                lock (gate) dirty = pendingActivity != null;

                // One thread does everything: Discord answers each command with exactly one frame,
                // so read that answer right after sending (reading and writing a pipe from two
                // threads at once can lock up on Windows).
                bool alive = true;
                while (running && alive && pipe.IsConnected)
                {
                    string send = null;
                    lock (gate)
                    {
                        if (dirty) { send = pendingActivity; dirty = false; }
                    }
                    if (send != null)
                    {
                        string json = "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + pid + ",\"activity\":" + send + "},\"nonce\":\"" + Guid.NewGuid().ToString("N") + "\"}";
                        Write(pipe, OpFrame, json);
                        alive = Read(pipe, out int answer, out string reply) && answer != OpClose;
                        if (alive && reply != null && reply.Contains("\"evt\":\"ERROR\"")) LastError = reply;
                    }
                    if (alive) wake.WaitOne(1000);
                }

                if (!running && pipe.IsConnected)
                {
                    // leaving: clear the status straight away instead of waiting for Discord to notice
                    try { Write(pipe, OpFrame, "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + pid + ",\"activity\":null},\"nonce\":\"bye\"}"); } catch { }
                }
            }
            catch (Exception) { }
            finally
            {
                Connected = false;
                try { pipe?.Dispose(); } catch { }
            }
            if (running) wake.WaitOne(5000);
        }
    }

    private static NamedPipeClientStream Connect()
    {
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.None);
            try
            {
                pipe.Connect(200);
                if (pipe.IsConnected) return pipe;
            }
            catch (Exception) { }
            pipe.Dispose();
        }
        return null;
    }

    private static void Write(Stream s, int op, string json)
    {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] frame = new byte[8 + body.Length];
        BitConverter.GetBytes(op).CopyTo(frame, 0);
        BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
        body.CopyTo(frame, 8);
        s.Write(frame, 0, frame.Length);
        s.Flush();
    }

    private static bool Read(Stream s, out int op, out string json)
    {
        op = -1; json = null;
        var head = new byte[8];
        if (!ReadExact(s, head, 8)) return false;
        op = BitConverter.ToInt32(head, 0);
        int len = BitConverter.ToInt32(head, 4);
        if (len < 0 || len > 1 << 20) return false;
        var body = new byte[len];
        if (!ReadExact(s, body, len)) return false;
        json = Encoding.UTF8.GetString(body);
        return true;
    }

    private static bool ReadExact(Stream s, byte[] buf, int count)
    {
        int got = 0;
        try
        {
            while (got < count)
            {
                int n = s.Read(buf, got, count - got);
                if (n <= 0) return false;
                got += n;
            }
        }
        catch (Exception) { return false; }
        return true;
    }

    // ---------------- json helpers ----------------

    public static string Str(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
