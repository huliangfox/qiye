using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Qiye
{
    public class Favorite
    {
        public string name { get; set; }
        public string path { get; set; }
    }

    // The exported Clover seed is immutable. User changes live in a separate profile.
    internal sealed class Library
    {
        internal readonly string Profile;
        internal readonly string Seed = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Clover.json");
        internal readonly string FileName;
        internal List<Favorite> Items { get; private set; }
        internal string Notice;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        internal Library(string profile)
        {
            Profile = profile;
            Directory.CreateDirectory(profile);
            I18n.Load(profile);
            FileName = Path.Combine(profile, "favorites.json");
            if (!File.Exists(FileName) && !File.Exists(FileName + ".bak"))
            {
                Commit(new List<Favorite>());
                return;
            }
            try { Items = Read(FileName); }
            catch (Exception)
            {
                var restored = Read(FileName + ".bak");
                if (File.Exists(FileName))
                    File.Move(FileName, Path.Combine(profile, "unreadable-" + Guid.NewGuid().ToString("N") + ".json"));
                Commit(restored);
                Notice = I18n.T("status.restoredBackup");
            }
        }

        internal static string Normalize(string value)
        {
            string path = (value ?? "").Trim().Trim('"');
            if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                path = new Uri(path).LocalPath;
            path = path.Replace('/', '\\');
            if (path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\") ||
                !(path.StartsWith(@"\\") || (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\')))
                throw new InvalidDataException(I18n.T("err.fullPathRequired"));
            path = Path.GetFullPath(path);
            return path.Length > Path.GetPathRoot(path).Length ? path.TrimEnd('\\') : path;
        }

        internal static bool Same(string a, string b)
        {
            return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        internal static string ShortName(string path)
        {
            var name = Path.GetFileName(path);
            return String.IsNullOrEmpty(name) ? path : name;
        }

        internal Favorite Find(string path)
        {
            return Items.FirstOrDefault(x => Same(path, x.path));
        }

        internal List<Favorite> Read(string file)
        {
            var items = json.Deserialize<List<Favorite>>(File.ReadAllText(file, Encoding.UTF8));
            if (items == null) throw new InvalidDataException(I18n.T("err.readFavoritesFailed"));
            foreach (var item in items)
            {
                if (item == null || String.IsNullOrWhiteSpace(item.name))
                    throw new InvalidDataException(I18n.T("err.missingFavoriteName"));
                item.path = Normalize(item.path);
            }
            return items;
        }

        internal void Export(string path)
        {
            if (Same(path, Seed) || Same(path, FileName) || Same(path, FileName+".bak"))
                throw new IOException(I18n.T("err.chooseNewExportName"));
            Write(path, Items, false);
        }

        private void Write(string file, List<Favorite> items, bool keepBackup)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json.Serialize(items), new UTF8Encoding(false));
                if (File.Exists(file))
                    File.Replace(temp, file, keepBackup ? file + ".bak" : null);
                else File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal void Commit(List<Favorite> next)
        {
            Write(FileName, next, true);
            Items = next;
        }
    }
}
