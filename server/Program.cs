using FFO.Server;
using FFO.Shared;

Console.WriteLine("==============================================");
Console.WriteLine("  OLD FREE FIRE ONLINE — Dedicated Server");
Console.WriteLine("  Original fan-inspired battle royale. Not affiliated with Garena.");
Console.WriteLine("==============================================");

ServerConfig config = ServerConfig.FromEnvironment();

string dataDir = Environment.GetEnvironmentVariable("FFO_DATA_DIR")
                 ?? Path.Combine(AppContext.BaseDirectory, "data");
Directory.CreateDirectory(dataDir);
string dbPath = Path.Combine(dataDir, "players.db");

using var accounts = new Accounts(dbPath);
var server = new GameServer(config, accounts);
server.Start();

Console.WriteLine($"Listening on UDP 0.0.0.0:{server.Port}");
Console.WriteLine($"Accounts database: {dbPath}");
Console.WriteLine($"Match capacity: {config.MaxPlayersPerMatch} humans (no bots)");
Console.WriteLine($"Protocol version: {GameConstants.ProtocolVersion}, tick rate: {GameConstants.TickRate} Hz");
Console.WriteLine("Press Ctrl+C to stop.");

using var shutdown = new ManualResetEventSlim(false);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Set();
};

AppDomain.CurrentDomain.ProcessExit += (_, _) => shutdown.Set();
shutdown.Wait();

server.Stop();
Console.WriteLine("Server stopped.");
