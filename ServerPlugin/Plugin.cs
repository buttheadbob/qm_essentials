using System;
using System.IO;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using PluginSdk;
using PluginSdk.Commands;
using Sandbox.Engine.Multiplayer;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using ServerPlugin.AutoCommands;
using ServerPlugin.Features.Administration;
using ServerPlugin.Features.Core;
using Shared.Config;
using Shared.Core;
using Shared.Logging;
using Shared.Patches;
using Shared.Plugin;
using VRage.FileSystem;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.GameServices;
using VRage.Plugins;
using VRageMath;
// Define assembly version when compiled by Magnetar
#if !LOCAL_BUILD
using System.Reflection;

[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

#endif

namespace ServerPlugin;

// ReSharper disable once UnusedType.Global
public partial class Plugin : IPlugin, ICommonPlugin
{
    public static string Name => ServerIdentity.Name;
    public static Plugin Instance { get; private set; }

    public long Tick { get; private set; }
    private static bool failed;

    public IPluginLogger Log => Logger;
    private static readonly IPluginLogger Logger = new PluginLogger(Name);

    public IPluginConfig Config => config?.Data;

    // Discovered by the Quasar agent, which scans public instance properties for the first
    // whose declared type is assignable to PluginSdk.Config.PluginConfig. The Config property
    // above is typed as the IPluginConfig interface (required by ICommonPlugin) and is NOT
    // assignable to PluginSdk's PluginConfig, so it is skipped. This concrete-typed property
    // makes the config visible; the "PluginConfig" name also gives it priority.
    public PluginConfig PluginConfig => config?.Data;

    /// <summary>Writes the current config to disk immediately, as the Quasar UI does after an apply.</summary>
    public void SaveConfigNow() => config?.SaveNow();

    private PersistentConfig<PluginConfig> config;
    private static readonly string ConfigFileName = $"{Name}.cfg";

    // Timed/triggered server command sequences. Null until Init has run.
    public AutoCommandExecutor AutoCommands { get; private set; }
    private CleanupLookNotifications cleanupLookNotifications;
    private static MyMultiplayerBase sessionMultiplayer;

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining
    )]
    public void Init(object gameInstance)
    {
#if DEBUG
        // Allow the debugger some time to connect once the plugin assembly is loaded
        Thread.Sleep(100);
#endif

        Instance = this;

        Log.Info("Loading");

        var configPath = PluginPaths.ConfigFile;
        PluginPaths.MigrateLegacyFiles(Log);
        ConfigImporter.TryAutoImport(Log);
        config = PersistentConfig<PluginConfig>.Load(Log, configPath);
        DiscordLogRelay.Init();

        var gameVersion = MyFinalBuildConstants.APP_VERSION_STRING.ToString();
        Common.SetPlugin(this, gameVersion, PluginPaths.DataDir);

        ServerCommands.Register(Assembly.GetExecutingAssembly());

        AutoCommands = new AutoCommandExecutor(config.Data, Log);
        cleanupLookNotifications = new CleanupLookNotifications(config.Data);
        MotdFeature.Init();
        ServerControl.Terminating += OnTerminating;
        MySession.AfterLoading += OnSessionLoaded;
        MySession.OnUnloading += OnSessionUnloading;
        Sandbox.Game.World.MySession.OnUnloading += Regions.RegionRuntime.Reset;

        Harmony harmony = new Harmony(Name);
        if (!PatchHelpers.HarmonyPatchAll(Log, harmony))
        {
            failed = true;
            return;
        }

        CommandPermissions.TryInstall(harmony, Log);

        Log.Debug("Successfully loaded");
    }

    public void Dispose()
    {
        try
        {
            DiscordLogRelay.Shutdown();
            AutoCommands?.Dispose();
            MySession.AfterLoading -= OnSessionLoaded;
            MySession.OnUnloading -= OnSessionUnloading;
            OnSessionUnloading();
            ServerControl.Terminating -= OnTerminating;
            Sandbox.Game.World.MySession.OnUnloading -= Regions.RegionRuntime.Reset;
            Regions.RegionRuntime.Reset();
            ShipFixer.ShipFixerCluster.Dispose();
            ClusterCommands.Dispose();
            // IMPORTANT: Do NOT call harmony.UnpatchAll() here! It may break other plugins.
        }
        catch (Exception ex)
        {
            Log.Critical(ex, "Dispose failed");
        }

        Instance = null;
    }

    private static void OnSessionLoaded()
    {
        try
        {
            WorldSession.Begin();
            MotdFeature.Clear();
            BackpacksFeature.Hook();
            SuitRefillFeature.Clear();

            sessionMultiplayer = MyMultiplayer.Static;
            if (sessionMultiplayer != null)
            {
                sessionMultiplayer.ClientJoined += OnClientJoined;
                sessionMultiplayer.ClientLeft += OnClientLeft;
            }

            if (Plugin.Instance?.PluginConfig?.StopShipsOnStart == true)
                StopShips();
        }
        catch (Exception e)
        {
            Plugin.Instance?.Log.Warning(e, "Session start feature setup failed");
        }
    }

    private static void OnSessionUnloading()
    {
        try
        {
            WorldSession.End();
            if (sessionMultiplayer != null)
            {
                sessionMultiplayer.ClientJoined -= OnClientJoined;
                sessionMultiplayer.ClientLeft -= OnClientLeft;
                sessionMultiplayer = null;
            }

            BackpacksFeature.Unhook();
            BackpacksFeature.Clear();
            SuitRefillFeature.Clear();
            MotdFeature.Clear();
        }
        catch (Exception e)
        {
            Plugin.Instance?.Log.Warning(e, "Session stop feature cleanup failed");
        }
    }

    private static void OnClientJoined(ulong steamId, string name) =>
        MotdFeature.OnClientJoined(steamId);

    private static void OnClientLeft(ulong steamId, MyChatMemberStateChangeEnum change) =>
        MotdFeature.OnClientLeft(steamId);

    private static void StopShips()
    {
        foreach (MyEntity entity in MyEntities.GetEntities())
            entity.Physics?.SetSpeeds(Vector3.Zero, Vector3.Zero);
    }

    private void OnTerminating(ServerTerminationKind kind)
    {
        // The countdown/warning sequences run from the !ess restart / !ess stop commands.
        // This only observes admin-driven termination (e.g. the host's own commands) for the log.
        Log.Info("Server {0} requested by admin", kind);
    }

    public void Update()
    {
        if (failed)
            return;

#if DEBUG
        CustomUpdate();
        Tick++;
#else
        try
        {
            CustomUpdate();
            Tick++;
        }
        catch (Exception e)
        {
            Log.Critical(e, "Update failed");
            failed = true;
        }
#endif
    }

    private void CustomUpdate()
    {
        PatchHelpers.PatchUpdates();
        MotdFeature.Update();
        BackpacksFeature.Update();
        SuitRefillFeature.Update();
        AutoCommands?.Update();
        cleanupLookNotifications?.Update();
        Regions.RegionIndicators.Update(Tick);
        ShipFixer.ShipFixerCluster.Update(Tick);
        ClusterCommands.Update(Tick);
    }
}
