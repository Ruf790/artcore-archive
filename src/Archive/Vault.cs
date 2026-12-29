using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>
    /// The remembered passwords, the one used last first. On the disk they are locked by Windows (DPAPI) with the account of this user:
    /// another user or another computer cannot read the file.
    /// </summary>
    static class Vault
    {
        const int Max = 200;
        static string FilePath => AppPaths.DataFile("passwords.json");

        public static string Lock(string text) => text.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));

        /// <summary>null = locked by somebody else, or broken.</summary>
        public static string? Unlock(string secret)
        {
            if (secret.Length == 0) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(secret), null, DataProtectionScope.CurrentUser)); }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException) { return null; }
        }

        public static List<string> All()
        {
            try { return File.Exists(FilePath) ? Json.ParseObject(File.ReadAllText(FilePath, Encoding.UTF8)).Strings("passwords").Select(Unlock).Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).ToList() : new List<string>(); }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException) { return new List<string>(); }
        }

        static void Save(List<string> l)
        {
            try { AppPaths.WriteAtomic(FilePath, new UTF8Encoding(false).GetBytes(Json.Write(new JObj { ["passwords"] = l.Take(Max).Select(Lock).ToList() }))); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        /// <summary>To the front, whether it was there or not.</summary>
        public static void Add(string password)
        {
            if (password.Length == 0) return;
            var l = All();
            if (l.Count > 0 && l[0] == password) return;
            l.Remove(password);
            l.Insert(0, password);
            Save(l);
        }

        public static void Remove(string password) { var l = All(); if (l.Remove(password)) Save(l); }
    }
}
