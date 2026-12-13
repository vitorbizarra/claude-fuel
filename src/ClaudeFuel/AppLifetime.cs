using System.Diagnostics;
using Microsoft.Win32;

namespace ClaudeFuel;

/// <summary>
/// Pede às instâncias em execução que saiam. O instalador precisa disso antes de
/// atualizar ou desinstalar, porque o .exe aberto trava os arquivos.
/// Sair "por bem" importa: é na saída que o widget devolve o espaço da barra de tarefas.
/// </summary>
internal static class AppLifetime
{
    public const string ExitEventName = @"Local\ClaudeFuel.Exit";

    public static void CloseRunningInstances()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(ExitEventName, out var exit))
                using (exit) exit.Set();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "sinal de saída");
        }

        int me = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("ClaudeFuel"))
        {
            using (p)
            {
                if (p.Id == me) continue;
                try
                {
                    if (!p.WaitForExit(5000)) p.Kill();
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "encerrar instância");
                }
            }
        }
    }
}

/// <summary>Entrada "Iniciar com o Windows" em HKCU\...\Run (não precisa de admin).</summary>
internal static class StartupRegistration
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "ClaudeFuel";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    /// <summary>
    /// Registra o .exe atual. Instalado pelo Velopack, ele fica em
    /// %LocalAppData%\ClaudeFuel\current\, caminho que não muda entre atualizações.
    /// </summary>
    public static void Enable()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "ativar inicialização");
        }
    }

    public static void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "desativar inicialização");
        }
    }
}
