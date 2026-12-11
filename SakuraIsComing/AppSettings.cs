using System;
using System.IO;
using System.Text.Json;

namespace SakuraIsComing
{
    public sealed class AppSettings
    {
        public int Density { get; set; } = 2;
        public bool Paused { get; set; }
        public bool ShowTree { get; set; } = true;
        public bool RealisticPetals { get; set; }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SakuraIsComing",
            "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        if (loaded.Density < 1 || loaded.Density > 3) loaded.Density = 2;
                        return loaded;
                    }
                }
            }
            catch
            {
                // 配置坏了就用默认值，别让程序起不来
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                string? dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // 存不了就算了，不影响运行
            }
        }
    }
}