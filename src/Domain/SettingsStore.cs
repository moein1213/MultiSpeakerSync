using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace MultiSpeakerSync.Domain
{
    public sealed class SettingsStore
    {
        private readonly string _settingsPath;
        private readonly string _backupPath;
        private readonly object _ioLock = new object();

        public string SettingsPath { get { return _settingsPath; } }

        public SettingsStore()
            : this(Path.Combine(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiSpeakerSync"),
                "settings.json"))
        {
        }

        public SettingsStore(string settingsPath)
        {
            if (string.IsNullOrEmpty(settingsPath)) throw new ArgumentNullException("settingsPath");
            _settingsPath = settingsPath;
            _backupPath = settingsPath + ".bak";
        }

        public AppSettings Load()
        {
            lock (_ioLock)
            {
                AppSettings loaded = TryRead(_settingsPath);
                if (loaded != null) return loaded;

                loaded = TryRead(_backupPath);
                if (loaded != null) return loaded;

                var defaults = new AppSettings();
                defaults.Normalize();
                return defaults;
            }
        }

        public bool Save(AppSettings settings)
        {
            if (settings == null) return false;
            lock (_ioLock)
            {
                try
                {
                    settings.Normalize();
                    string dir = Path.GetDirectoryName(_settingsPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    string tmpPath = _settingsPath + ".tmp";
                    var ser = new DataContractJsonSerializer(typeof(AppSettings));
                    using (var ms = new MemoryStream())
                    {
                        ser.WriteObject(ms, settings);
                        byte[] data = ms.ToArray();
                        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            fs.Write(data, 0, data.Length);
                            fs.Flush(true);
                        }
                    }

                    if (File.Exists(_settingsPath))
                    {
                        try
                        {
                            File.Replace(tmpPath, _settingsPath, _backupPath, true);
                        }
                        catch
                        {
                            File.Copy(tmpPath, _settingsPath, true);
                            File.Delete(tmpPath);
                        }
                    }
                    else
                    {
                        File.Move(tmpPath, _settingsPath);
                    }
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        private static AppSettings TryRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0 || bytes.Length > 1048576) return null;
                var ser = new DataContractJsonSerializer(typeof(AppSettings));
                using (var ms = new MemoryStream(bytes))
                {
                    var obj = ser.ReadObject(ms) as AppSettings;
                    if (obj == null) return null;
                    obj.Normalize();
                    return obj;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
