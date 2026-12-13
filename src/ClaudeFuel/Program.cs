using Velopack;

namespace ClaudeFuel;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Precisa ser a primeira coisa a rodar: na instalação, atualização e
        // desinstalação o Velopack executa este mesmo .exe com argumentos especiais,
        // chama o hook correspondente e encerra o processo aqui.
        VelopackApp.Build()
            .OnFirstRun(_ => StartupRegistration.Enable())
            .OnBeforeUpdateFastCallback(_ => AppLifetime.CloseRunningInstances())
            .OnBeforeUninstallFastCallback(_ =>
            {
                StartupRegistration.Disable();
                AppLifetime.CloseRunningInstances();
            })
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
