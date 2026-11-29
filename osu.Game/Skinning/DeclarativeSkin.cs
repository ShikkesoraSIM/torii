// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using osu.Framework.Graphics.Declarative.Skins;
using osu.Game.Database;
using osu.Game.IO;

namespace osu.Game.Skinning
{
    /// <summary>
    /// A folder-backed declarative UI skin stored in the user's game data <c>skins/</c> directory
    /// and selectable through <see cref="SkinManager"/> just like any regular skin.
    /// Falls back to <see cref="TrianglesSkin"/> for gameplay textures/samples.
    /// </summary>
    public class DeclarativeSkin : TrianglesSkin
    {
        public string SkinDirectory { get; }
        public string FolderName { get; }

        public DeclarativeSkin(SkinInfo skinInfo, string skinDirectory, IStorageResourceProvider resources)
            : base(skinInfo, resources)
        {
            SkinDirectory = skinDirectory;
            FolderName = Path.GetFileName(skinDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        /// <summary>
        /// Produces a stable, deterministic GUID for a folder-backed declarative skin so selection
        /// persists across restarts via <see cref="Configuration.OsuSetting.Skin"/>.
        /// </summary>
        public static Guid CreateIdForFolderName(string folderName)
        {
            string key = $"torii-declarative-skin:{folderName.Trim().ToLowerInvariant()}";
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
            Span<byte> guidBytes = stackalloc byte[16];
            hash.AsSpan(0, 16).CopyTo(guidBytes);
            return new Guid(guidBytes);
        }

        public static SkinInfo CreateInfoFromDirectory(string directoryPath)
        {
            string trimmed = directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string folderName = Path.GetFileName(trimmed);
            string displayName = folderName;
            string author = "User";

            string manifestPath = Path.Combine(trimmed, "skin.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    using var stream = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    var manifest = JsonConvert.DeserializeObject<SkinManifest>(reader.ReadToEnd());
                    if (!string.IsNullOrWhiteSpace(manifest?.Name))
                        displayName = manifest.Name;
                    if (!string.IsNullOrWhiteSpace(manifest?.Author))
                        author = manifest.Author;
                }
                catch
                {
                    // Fall back to folder name if skin.json is temporarily malformed during live edits.
                }
            }

            return new SkinInfo
            {
                ID = CreateIdForFolderName(folderName),
                Name = displayName,
                Creator = author,
                Protected = true,
            };
        }
    }
}
