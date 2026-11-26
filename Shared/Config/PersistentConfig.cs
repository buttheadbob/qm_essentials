using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Xml.Serialization;
using Shared.Logging;

namespace Shared.Config;

// Simple class that manages saving plugin configuration to disk using XML serialization.
// Can automatically save on changes by implementing <see cref="T:System.ComponentModel.INotifyPropertyChanged" /> in the data class.
/// <typeparam name="T">Data class type</typeparam>
public class PersistentConfig<T> : IDisposable
    where T : class, INotifyPropertyChanged, new()
{
    private T data;
    private Timer saveConfigTimer;
    private const int SaveDelay = 500;
    private readonly IPluginLogger log;

    private string Path { get; }

    public T Data
    {
        get => data;
        private set
        {
            if (data != null)
                data.PropertyChanged -= OnPropertyChanged;

            data = value;
            data.PropertyChanged += OnPropertyChanged;
        }
    }

    ~PersistentConfig() => Dispose();

    private PersistentConfig(string path, T data = null, IPluginLogger log = null)
    {
        Path = path;
        this.log = log;
        Data = data;
    }

    private void SaveLater()
    {
        if (saveConfigTimer == null)
            saveConfigTimer = new Timer(x => Save());

        saveConfigTimer.Change(SaveDelay, -1);
    }

    private void OnPropertyChanged(object sender, PropertyChangedEventArgs e) => SaveLater();

    public static PersistentConfig<T> Load(IPluginLogger log, string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var xmlSerializer = new XmlSerializer(typeof(T));
                using (var streamReader = File.OpenText(path))
                    return new PersistentConfig<T>(
                        path,
                        (T)xmlSerializer.Deserialize(streamReader),
                        log
                    );
            }
        }
        catch (Exception e)
        {
            log.Error(e, "Failed to load configuration file: {0}", path);
            try
            {
                var timestamp = DateTime.Now.ToString("yyyyMMdd-hhmmss");
                var corruptedPath = $"{path}.corrupted.{timestamp}.txt";
                log.Info("Moving corrupted configuration file: {0} => {1}", path, corruptedPath);
                File.Move(path, corruptedPath);
            }
            catch (Exception)
            {
                // Ignored
            }
        }

        log.Info("Writing default configuration file: {0}", path);
        var config = new PersistentConfig<T>(path, new T(), log);
        config.Save();
        return config;
    }

    /// <summary>Writes the current data immediately instead of waiting for the save timer.</summary>
    public void SaveNow() => Save();

    private void Save(string path = null)
    {
        if (path == null)
            path = Path;

        string temporary = path + ".tmp";
        try
        {
            // Write beside the target and replace it in one step, so a crash or a
            // half-written file never leaves the admin without a config.
            using (var text = File.CreateText(temporary))
                new XmlSerializer(typeof(T)).Serialize(text, Data);

            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        catch (Exception e)
        {
            log?.Error(e, "Failed to save configuration file: {0}", path);
            try
            {
                File.Delete(temporary);
            }
            catch (Exception)
            {
                // Ignored
            }
        }
    }

    public void Dispose()
    {
        try
        {
            if (Data is INotifyPropertyChanged d)
                d.PropertyChanged -= OnPropertyChanged;

            saveConfigTimer?.Dispose();
            Save();
        }
        catch
        {
            // Ignored
        }
    }
}
