using System;
using System.IO;
using System.Text;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Online.Persistence
{
    /// <summary>
    /// Atomic JSON file reader/writer with corrupt-file quarantine (.corrupt backup) and
    /// transient I/O error separation (never quarantines a temporarily locked file).
    /// </summary>
    internal static class JsonFileStore
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static PersistenceLoadResult<TDto> Load<TDto>(string path, Func<TDto, bool> validator, string label)
            where TDto : class
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is required.", nameof(path));
            if (validator == null) throw new ArgumentNullException(nameof(validator));

            if (!File.Exists(path))
            {
                return new PersistenceLoadResult<TDto>(null, SaveLoadStatus.NotFound);
            }

            string json;
            try
            {
                json = File.ReadAllText(path, Utf8NoBom);
            }
            catch (IOException ex)
            {
                return new PersistenceLoadResult<TDto>(
                    null,
                    SaveLoadStatus.IoError,
                    $"{label} save file could not be accessed right now ({ex.GetType().Name}).");
            }
            catch (UnauthorizedAccessException ex)
            {
                return new PersistenceLoadResult<TDto>(
                    null,
                    SaveLoadStatus.IoError,
                    $"{label} save file access was denied ({ex.GetType().Name}).");
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                return QuarantineCorrupt<TDto>(path, $"{label} save file was empty and was reset to defaults.");
            }

            try
            {
                TDto dto = JsonUtility.FromJson<TDto>(json);
                if (dto == null || !validator(dto))
                {
                    return QuarantineCorrupt<TDto>(path, $"{label} save file was corrupt or invalid and was reset to defaults.");
                }

                return new PersistenceLoadResult<TDto>(dto, SaveLoadStatus.Loaded);
            }
            catch (Exception ex)
            {
                return QuarantineCorrupt<TDto>(
                    path,
                    $"{label} save file was corrupt ({ex.GetType().Name}) and was reset to defaults.");
            }
        }

        public static void Save<TDto>(string path, TDto dto) where TDto : class
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is required.", nameof(path));
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonUtility.ToJson(dto, prettyPrint: true);
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json, Utf8NoBom);

            if (File.Exists(path))
            {
                File.Replace(tempPath, path, null);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }

        public static void DeleteIfExists(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private static PersistenceLoadResult<TDto> QuarantineCorrupt<TDto>(string path, string notice)
            where TDto : class
        {
            try
            {
                string corruptPath = path + ".corrupt";
                if (File.Exists(corruptPath))
                {
                    File.Delete(corruptPath);
                }

                if (File.Exists(path))
                {
                    File.Move(path, corruptPath);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-004] Could not quarantine corrupt save file '{path}': {ex.Message}");
            }

            return new PersistenceLoadResult<TDto>(null, SaveLoadStatus.ResetFromCorrupt, notice);
        }
    }
}
