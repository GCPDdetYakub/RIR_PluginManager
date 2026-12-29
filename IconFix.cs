#if !NETFRAMEWORK
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Formats.Nrbf;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Threading;
using HarmonyLib;

namespace RIR_PluginManager
{
    /// Восстановление ресурсов (иконок), сохранённых старыми плагинами в формате BinaryFormatter.
    ///
    /// В .NET 9+ BinaryFormatter удалён, и ResourceManager.GetObject для таких ресурсов
    /// выбрасывает PlatformNotSupportedException. Здесь этот вызов перехватывается (Harmony, finalizer):
    /// если он упал, данные ресурса читаются как структура через System.Formats.Nrbf
    /// (официальный безопасный разборщик формата, код плагина не выполняется),
    /// из них достаются байты картинки, и вызывающему возвращается готовый Bitmap или Icon.
    /// Все остальные ресурсы и ошибки проходят как обычно.
    public static class IconFix
    {
        public static bool Active { get; private set; }
        public static string Status { get; private set; } = L.T("не запускался", "not started");

        static int _restored, _failed;
        // Каким путём пришёл восстановленный ресурс (ТР-16, этап 1: сколько иконок перестанет чиниться без Harmony):
        // стандартный класс ресурсов (Properties.Resources), форма WinForms (ComponentResourceManager), прочие.
        static int _standard, _forms, _other;
        enum Kind { Standard, Form, Other }
        static readonly ConcurrentDictionary<string, Kind> _kinds = new ConcurrentDictionary<string, Kind>();

        /// Восстановлено ресурсов за сеанс.
        public static int Restored => _restored;
        /// Не удалось восстановить.
        public static int Failed => _failed;
        static readonly ConcurrentDictionary<string, Recovered> _cache = new ConcurrentDictionary<string, Recovered>();
        static readonly FieldInfo MainAssemblyField =
            typeof(ResourceManager).GetField("MainAssembly", BindingFlags.Instance | BindingFlags.NonPublic);

        sealed class Recovered
        {
            public byte[] Data;
            public bool IsIcon;

            public object Create()
            {
                // Поток не закрываем: GDI+ требует, чтобы он жил вместе с Bitmap
                var ms = new MemoryStream(Data, writable: false);
                if (IsIcon) return new Icon(ms);
                return new Bitmap(ms);
            }
        }

        /// Типы ресурсов, которые умеем восстанавливать.
        public static bool IsSupportedType(string resourceTypeName)
        {
            if (string.IsNullOrEmpty(resourceTypeName)) return false;
            var t = resourceTypeName.Split(',')[0].Trim();
            return t == "System.Drawing.Bitmap" || t == "System.Drawing.Icon";
        }

        public static void Install()
        {
            try
            {
                if (MainAssemblyField == null)
                    throw new MissingFieldException("ResourceManager.MainAssembly");

                var harmony = new Harmony("rir_pluginmanager.iconfix");
                var finalizer = new HarmonyMethod(typeof(IconFix).GetMethod(nameof(Finalizer), BindingFlags.Static | BindingFlags.NonPublic));

                // В .NET оба публичных GetObject сходятся во внутреннем GetObject(string, CultureInfo, bool)
                var inner = AccessTools.Method(typeof(ResourceManager), "GetObject",
                    new[] { typeof(string), typeof(CultureInfo), typeof(bool) });
                if (inner != null)
                {
                    harmony.Patch(inner, finalizer: finalizer);
                }
                else
                {
                    harmony.Patch(AccessTools.Method(typeof(ResourceManager), "GetObject", new[] { typeof(string) }), finalizer: finalizer);
                    harmony.Patch(AccessTools.Method(typeof(ResourceManager), "GetObject", new[] { typeof(string), typeof(CultureInfo) }), finalizer: finalizer);
                }

                Active = true;
                Status = L.T("работает", "active");
                PluginStore.Log(L.T("IconFix: перехват ResourceManager.GetObject установлен", "IconFix: ResourceManager.GetObject hook installed") +
                                (inner != null ? L.T(" (внутренний метод)", " (internal method)") : L.T(" (публичные методы)", " (public methods)")));
            }
            catch (Exception ex)
            {
                Active = false;
                Status = L.T("не установлен: ", "not installed: ") + ex.Message;
                PluginStore.Log(L.T("IconFix не установлен: ", "IconFix not installed: ") + ex);
            }
        }

        public static string Summary() =>
            L.T($"IconFix: восстановлено {_restored} (стандартный класс: {_standard}, формы: {_forms}, прочие: {_other}), не удалось {_failed}",
                $"IconFix: restored {_restored} (standard class: {_standard}, forms: {_forms}, other: {_other}), failed {_failed}");

        /// Путь, которым пришёл ресурс. Сгенерированный класс ресурсов (Properties.Resources в C#, My.Resources в VB)
        /// ищется по устройству, а не по имени (имя класса часто не совпадает с BaseName: GroupDisplay.My.Resources.Resources
        /// при BaseName GroupDisplay.Resources): в сборке есть тип со статическим полем типа ResourceManager и статическим
        /// свойством ResourceManager, а геттер свойства создаёт его со строкой BaseName (читается из IL).
        /// Только чтение метаданных и IL: GetValue не вызывается, статический конструктор плагина не запускается.
        static Kind Classify(ResourceManager rm, Assembly asm, string baseName)
        {
            if (rm is System.ComponentModel.ComponentResourceManager) return Kind.Form;
            if (rm.GetType() != typeof(ResourceManager)) return Kind.Other;
            try { return StandardBaseNames(asm).Contains(baseName) ? Kind.Standard : Kind.Other; }
            catch { return Kind.Other; }
        }

        static readonly ConcurrentDictionary<Assembly, System.Collections.Generic.HashSet<string>> _standardNames =
            new ConcurrentDictionary<Assembly, System.Collections.Generic.HashSet<string>>();

        /// BaseName всех сгенерированных классов ресурсов сборки (один раз на сборку).
        internal static System.Collections.Generic.HashSet<string> StandardBaseNames(Assembly asm) =>
            _standardNames.GetOrAdd(asm, a =>
            {
                var names = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                Type[] types;
                try { types = a.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                catch { return names; }
                const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                foreach (var t in types)
                {
                    if (t == null) continue;
                    try
                    {
                        var prop = t.GetProperty("ResourceManager", Static);
                        if (prop == null || prop.PropertyType != typeof(ResourceManager)) continue;
                        bool hasField = false;
                        foreach (var f in t.GetFields(Static))
                            if (f.FieldType == typeof(ResourceManager)) { hasField = true; break; }
                        if (!hasField) continue;
                        var getter = prop.GetGetMethod(true);
                        var il = getter?.GetMethodBody()?.GetILAsByteArray();
                        foreach (var (op, operand, _) in IlReader.Walk(il))
                            if (op == 0x72)                                               // ldstr
                                try { names.Add(getter.Module.ResolveString(operand)); } catch { }
                    }
                    catch { }
                }
                return names;
            });

        static void Count(ResourceManager rm, Assembly asm, string baseName)
        {
            var key = asm.FullName + "|" + baseName;
            bool first = false;
            var kind = _kinds.GetOrAdd(key, _ => { first = true; return Classify(rm, asm, baseName); });
            switch (kind)
            {
                case Kind.Standard: Interlocked.Increment(ref _standard); break;
                case Kind.Form: Interlocked.Increment(ref _forms); break;
                default: Interlocked.Increment(ref _other); break;
            }
            // Ресурс восстановлен (Count вызывается только после успешного восстановления)
            if (first && kind != Kind.Standard)
                PluginStore.Log(L.T($"IconFix: {asm.GetName().Name}, {baseName} — {(kind == Kind.Form ? "форма" : "прочие")}: после удаления Harmony не восстановится",
                                    $"IconFix: {asm.GetName().Name}, {baseName} — {(kind == Kind.Form ? "form" : "other")}: will not be restored once Harmony is removed"));
        }

        // Имена параметров Harmony: __exception, __instance, __args, __result
        static Exception Finalizer(Exception __exception, ResourceManager __instance, object[] __args, ref object __result)
        {
            if (__exception == null) return null;
            if (!(__exception is NotSupportedException)) return __exception;     // PlatformNotSupportedException наследует его

            try
            {
                var name = __args != null && __args.Length > 0 ? __args[0] as string : null;
                if (name == null || __instance == null) return __exception;

                var obj = TryRecover(__instance, name);
                if (obj == null)
                {
                    Interlocked.Increment(ref _failed);
                    return __exception;
                }

                __result = obj;
                Interlocked.Increment(ref _restored);
                return null;                                   // исключение поглощено, вызывающий получил картинку
            }
            catch
            {
                return __exception;
            }
        }

        static object TryRecover(ResourceManager rm, string name)
        {
            var asm = MainAssemblyField.GetValue(rm) as Assembly;
            var baseName = rm.BaseName;
            if (asm == null || string.IsNullOrEmpty(baseName)) return null;

            var key = asm.FullName + "|" + baseName + "|" + name;
            var entry = _cache.GetOrAdd(key, _ => Decode(asm, baseName, name));
            var obj = entry?.Create();
            if (obj != null)
            {
                try { Count(rm, asm, baseName); } catch { }
            }
            return obj;
        }

        static Recovered Decode(Assembly asm, string baseName, string name)
        {
            try
            {
                using (var stream = asm.GetManifestResourceStream(baseName + ".resources"))
                {
                    if (stream == null) return null;
                    using (var reader = new ResourceReader(stream))
                    {
                        reader.GetResourceData(name, out string type, out byte[] data);
                        if (data == null || !IsSupportedType(type)) return null;

                        var root = NrbfDecoder.Decode(new MemoryStream(data));
                        if (!(root is ClassRecord cr)) return null;

                        var typeName = cr.TypeName.FullName;
                        if (typeName == "System.Drawing.Bitmap")
                        {
                            var bytes = GetBytes(cr, "Data");
                            return bytes == null ? null : new Recovered { Data = bytes };
                        }
                        if (typeName == "System.Drawing.Icon")
                        {
                            var bytes = GetBytes(cr, "IconData");
                            return bytes == null ? null : new Recovered { Data = bytes, IsIcon = true };
                        }
                        return null;
                    }
                }
            }
            catch (Exception ex)
            {
                PluginStore.Log(L.T($"IconFix: не удалось разобрать ресурс {name} в {asm.GetName().Name}: {ex.Message}",
                                    $"IconFix: could not parse resource {name} in {asm.GetName().Name}: {ex.Message}"));
                return null;
            }
        }

        static byte[] GetBytes(ClassRecord cr, string member)
        {
            if (!cr.HasMember(member)) return null;
            return (cr.GetArrayRecord(member) as SZArrayRecord<byte>)?.GetArray();
        }
    }
}
#else
namespace RIR_PluginManager
{
    /// На .NET Framework (Revit 2021–2024) BinaryFormatter есть, восстанавливать иконки не нужно.
    public static class IconFix
    {
        public static bool Active => false;
        public static string Status => L.T("не требуется на .NET Framework", "not needed on .NET Framework");
        public static int Restored => 0;
        public static int Failed => 0;
        public static bool IsSupportedType(string resourceTypeName) => false;
        public static void Install() { }
        public static string Summary() => "";
    }
}
#endif
