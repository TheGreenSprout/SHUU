using System;
using System.Collections.Generic;
using UnityEngine;

#region Platforms

#if UNITY_EDITOR_WIN || (!UNITY_EDITOR && UNITY_STANDALONE_WIN)
using System.Runtime.InteropServices;
using System.Text;
#elif UNITY_EDITOR_LINUX || (!UNITY_EDITOR && UNITY_STANDALONE_LINUX)
using System.IO;
using System.Xml;
#elif UNITY_EDITOR_OSX || (!UNITY_EDITOR && UNITY_STANDALONE_OSX)
using System.Runtime.InteropServices;
#endif

#endregion

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    internal static class NativePlayerPrefsKeys
    {
        #region Variables
        #if UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX || UNITY_EDITOR_OSX || (!UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX))
        public const bool IsSupported = true;
        #else
        public const bool IsSupported = false;
        #endif
        #endregion




        #region Logic
        public static List<string> GetKeys(out string error)
        {
            List<string> keys = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            error = null;

            try
            {
                foreach (string rawName in ReadRawNames())
                    if (TryResolve(rawName, out string key) && seen.Add(key)) keys.Add(key);
            }
            catch (Exception e) { error = e.Message; }

            return keys;
        }


        private static bool TryResolve(string rawName, out string key)
        {
            key = null;

            if (string.IsNullOrEmpty(rawName)) return false;


            foreach (string candidate in Candidates(rawName))
            {
                if (string.IsNullOrEmpty(candidate) || !PlayerPrefs.HasKey(candidate)) continue;

                key = candidate;
                return true;
            }

            return false;
        }

        private static IEnumerable<string> Candidates(string rawName)
        {
            #if UNITY_EDITOR_WIN || (!UNITY_EDITOR && UNITY_STANDALONE_WIN)
            yield return StripHashSuffix(rawName);
            #endif

            yield return rawName;
        }


        private static string StripHashSuffix(string name)
        {
            int index = name.LastIndexOf("_h", StringComparison.Ordinal);

            if (index < 0 || index + 2 >= name.Length) return name;


            for (int i = index + 2; i < name.Length; i++)
                if (name[i] < '0' || name[i] > '9') return name;

            return name.Substring(0, index);
        }
        #endregion



        #region Platforms

        #if UNITY_EDITOR_WIN || (!UNITY_EDITOR && UNITY_STANDALONE_WIN)


        #region Windows (registry)
        private static readonly IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));

        private const int KEY_READ = 0x20019;

        private const int ERROR_SUCCESS = 0;
        private const int ERROR_FILE_NOT_FOUND = 2;
        private const int ERROR_NO_MORE_ITEMS = 259;

        private const int MaxValueNameLength = 16384;


        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegOpenKeyExW")]
        private static extern int RegOpenKeyEx(IntPtr hKey, string subKey, int options, int samDesired, out IntPtr result);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegEnumValueW")]
        private static extern int RegEnumValue(IntPtr hKey, int index, StringBuilder valueName, ref int valueNameLength, IntPtr reserved, IntPtr type, IntPtr data, IntPtr dataLength);

        [DllImport("advapi32.dll", EntryPoint = "RegCloseKey")]
        private static extern int RegCloseKey(IntPtr hKey);



        private static string RegistryPath()
        {
            #if UNITY_EDITOR
            return $@"Software\Unity\UnityEditor\{Application.companyName}\{Application.productName}";
            #else
            return $@"Software\{Application.companyName}\{Application.productName}";
            #endif
        }


        private static List<string> ReadRawNames()
        {
            List<string> names = new List<string>();


            int opened = RegOpenKeyEx(HKEY_CURRENT_USER, RegistryPath(), 0, KEY_READ, out IntPtr key);

            if (opened == ERROR_FILE_NOT_FOUND) return names; // No PlayerPrefs saved yet
            if (opened != ERROR_SUCCESS) throw new InvalidOperationException($"Couldn't open the registry key HKCU\\{RegistryPath()} (error {opened}).");


            try
            {
                StringBuilder buffer = new StringBuilder(MaxValueNameLength);

                for (int i = 0; ; i++)
                {
                    buffer.Length = 0;
                    int length = buffer.Capacity;

                    int result = RegEnumValue(key, i, buffer, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

                    if (result == ERROR_NO_MORE_ITEMS) break;
                    if (result != ERROR_SUCCESS) throw new InvalidOperationException($"Couldn't read value {i} of HKCU\\{RegistryPath()} (error {result}).");


                    names.Add(buffer.ToString());
                }
            }
            finally { RegCloseKey(key); }


            return names;
        }
        #endregion


        #elif UNITY_EDITOR_LINUX || (!UNITY_EDITOR && UNITY_STANDALONE_LINUX)


        #region Linux (prefs xml)
        private static IEnumerable<string> CandidateFiles()
        {
            string relative = Path.Combine("unity3d", Application.companyName, Application.productName, "prefs");

            string home = Environment.GetEnvironmentVariable("HOME");
            string configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");


            HashSet<string> paths = new HashSet<string>();

            if (!string.IsNullOrEmpty(configHome)) paths.Add(Path.Combine(configHome, relative));

            if (!string.IsNullOrEmpty(home))
            {
                paths.Add(Path.Combine(home, ".config", relative));
                paths.Add(Path.Combine(home, ".local", "share", relative));
            }

            if (!string.IsNullOrEmpty(dataHome)) paths.Add(Path.Combine(dataHome, relative));


            return paths;
        }


        private static List<string> ReadRawNames()
        {
            List<string> names = new List<string>();

            XmlReaderSettings settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                IgnoreComments = true,
                IgnoreWhitespace = true
            };


            foreach (string path in CandidateFiles())
            {
                if (!File.Exists(path)) continue;

                using (XmlReader reader = XmlReader.Create(path, settings))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element || reader.Name != "pref") continue;

                        string name = reader.GetAttribute("name");

                        if (!string.IsNullOrEmpty(name)) names.Add(name);
                    }
                }
            }

            return names;
        }
        #endregion


        #elif UNITY_EDITOR_OSX || (!UNITY_EDITOR && UNITY_STANDALONE_OSX)


        #region macOS (CFPreferences)
        private const string CoreFoundationPath = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const string LibSystemPath = "/usr/lib/libSystem.dylib";

        private const int RTLD_LAZY = 0x1;


        [StructLayout(LayoutKind.Sequential)]
        private struct CFRange
        {
            public long location;
            public long length;
        }


        [DllImport(LibSystemPath)] private static extern IntPtr dlopen(string path, int mode);
        [DllImport(LibSystemPath)] private static extern IntPtr dlsym(IntPtr handle, string symbol);

        [DllImport(CoreFoundationPath)] private static extern IntPtr CFStringCreateWithCharacters(IntPtr allocator, [MarshalAs(UnmanagedType.LPWStr)] string chars, long length);
        [DllImport(CoreFoundationPath)] private static extern long CFStringGetLength(IntPtr str);
        [DllImport(CoreFoundationPath)] private static extern void CFStringGetCharacters(IntPtr str, CFRange range, IntPtr buffer);

        [DllImport(CoreFoundationPath)] private static extern IntPtr CFPreferencesCopyKeyList(IntPtr applicationId, IntPtr userName, IntPtr hostName);
        [DllImport(CoreFoundationPath)] [return: MarshalAs(UnmanagedType.U1)] private static extern bool CFPreferencesAppSynchronize(IntPtr applicationId);

        [DllImport(CoreFoundationPath)] private static extern long CFArrayGetCount(IntPtr array);
        [DllImport(CoreFoundationPath)] private static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, long index);

        [DllImport(CoreFoundationPath)] private static extern void CFRelease(IntPtr cf);



        private static IEnumerable<string> CandidateDomains()
        {
            HashSet<string> domains = new HashSet<string>(StringComparer.Ordinal);

            #if !UNITY_EDITOR
            if (!string.IsNullOrEmpty(Application.identifier)) domains.Add(Application.identifier);
            #endif

            domains.Add($"com.{Application.companyName}.{Application.productName}");
            domains.Add($"unity.{Application.companyName}.{Application.productName}");

            return domains;
        }


        private static List<string> ReadRawNames()
        {
            List<string> names = new List<string>();


            IntPtr coreFoundation = dlopen(CoreFoundationPath, RTLD_LAZY);
            if (coreFoundation == IntPtr.Zero) throw new InvalidOperationException("Couldn't load CoreFoundation.");

            IntPtr currentUser = ReadConstant(coreFoundation, "kCFPreferencesCurrentUser");
            IntPtr anyHost = ReadConstant(coreFoundation, "kCFPreferencesAnyHost");


            foreach (string domain in CandidateDomains())
            {
                IntPtr domainRef = CFStringCreateWithCharacters(IntPtr.Zero, domain, domain.Length);
                if (domainRef == IntPtr.Zero) continue;

                try
                {
                    CFPreferencesAppSynchronize(domainRef);

                    IntPtr keyList = CFPreferencesCopyKeyList(domainRef, currentUser, anyHost);
                    if (keyList == IntPtr.Zero) continue; // Nothing stored in this domain

                    try
                    {
                        long count = CFArrayGetCount(keyList);

                        for (long i = 0; i < count; i++)
                        {
                            string name = ToManagedString(CFArrayGetValueAtIndex(keyList, i));

                            if (!string.IsNullOrEmpty(name)) names.Add(name);
                        }
                    }
                    finally { CFRelease(keyList); }
                }
                finally { CFRelease(domainRef); }
            }

            return names;
        }


        private static IntPtr ReadConstant(IntPtr library, string symbol)
        {
            IntPtr address = dlsym(library, symbol);
            if (address == IntPtr.Zero) throw new InvalidOperationException($"Couldn't find {symbol} in CoreFoundation.");

            return Marshal.ReadIntPtr(address);
        }

        private static string ToManagedString(IntPtr cfString)
        {
            if (cfString == IntPtr.Zero) return null;


            long length = CFStringGetLength(cfString);
            if (length <= 0) return null;

            IntPtr buffer = Marshal.AllocHGlobal(checked((int)length * 2));

            try
            {
                CFStringGetCharacters(cfString, new CFRange { location = 0, length = length }, buffer);

                return Marshal.PtrToStringUni(buffer, (int)length);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        #endregion


        #else


        private static List<string> ReadRawNames() => new List<string>();

        
        #endif

        #endregion
    }
}
