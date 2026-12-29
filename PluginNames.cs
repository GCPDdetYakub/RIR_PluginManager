using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace RIR_PluginManager
{
    /// Название и версия плагина для окна — без загрузки и без выполнения кода плагина (только метаданные .NET).
    ///
    /// Порядок:
    /// 1. Пакеты: имя пакета (папка, без версии в конце) и версия (папка версии) — так их называет менеджер пакетов Rhino.
    /// 2. Имя, которое плагин сообщает Grasshopper: класс-наследник GH_AssemblyInfo, свойства Name и Version.
    ///    Обычно это просто строка в коде (ldstr + ret) — она читается из IL, метод не вызывается.
    /// 3. Название сборки из её свойств (AssemblyTitle, затем AssemblyProduct).
    /// 4. Если в папке несколько .gha с разными именами или ничего не нашлось — имя папки (файла)
    ///    без версии в конце (общее правило, без исключений под конкретные плагины).
    /// Ключ плагина в профилях и журнале не меняется: это источник и имя папки.
    internal static class PluginNames
    {
        public sealed class Info
        {
            public string Name;          // название для показа (без версии и служебных слов в конце)
            public string Version;       // версия для карточки или null
            public string FullName;      // полное название, если отличается от показанного (карточка, поиск), иначе null
            public string AssemblyName;  // имя, которое сообщает сборка, если строка названа по папке (9.27), иначе null
        }

        sealed class FileInfoCache
        {
            public DateTime Time;
            public long Length;
            public string GhName, GhVersion, Title, Product, InfoVersion, AsmVersion;
        }

        static readonly Dictionary<string, FileInfoCache> _cache = new Dictionary<string, FileInfoCache>(StringComparer.OrdinalIgnoreCase);

        public static Info Read(PluginGroup g)
        {
            var info = new Info();
            try
            {
                if (g.Source == "Packages")
                {
                    info.Name = StripPackageVersion(g.Name);   // «WiresRenderer 1.4.5» → «WiresRenderer»
                    info.Version = PackageVersion(g);
                }
                else if (g.Source == PluginStore.UserObjectsLabel)
                {
                    // Пункт из одних пользовательских объектов: название — вкладка Grasshopper, на которой лежит
                    // больше половины его .ghuser; иначе имя папки без версии. Корневые .ghuser сгруппированы по вкладке.
                    if (g.Key.StartsWith(PluginStore.UserObjectsLabel + "|:", StringComparison.Ordinal))
                        info.Name = g.Name.Length > 0 ? g.Name + L.T(" (без папки)", " (no folder)")
                                                       : L.T("UserObjects без плагина", "UserObjects without a plugin");
                    else
                    {
                        info.Name = MajorityCategory(g.ObjectFiles) ?? StripVersion(g.Name);
                    }
                    Shorten(info);
                    return info;
                }

                var files = g.Files.Select(f => (path: f, facts: Facts(f))).Where(x => x.facts != null).ToList();

                // Папка плагина и одна из его сборок называются одинаково (без версии, без учёта регистра, пробелов, «_» и «-»):
                // два источника согласны — это имя и показываем. GH_AssemblyInfo бывает заполнен неверно
                // (например, имя из шаблона другого проекта).
                if (info.Name == null && g.Folder != null)
                {
                    var folder = StripVersion(g.Name);
                    var key = Normalize(folder);
                    if (key.Length > 0 && g.Files.Any(f => Normalize(StripVersion(Path.GetFileNameWithoutExtension(f))) == key))
                        info.Name = folder;
                }

                if (info.Name == null)
                {
                    // Имя каждой сборки: из GH_AssemblyInfo, иначе AssemblyTitle, иначе AssemblyProduct.
                    // Все сборки с именем называют плагин одинаково — берём это имя, иначе имя папки без версии.
                    info.Name = Single(files.Select(x => FileName(x.facts))) ?? StripVersion(g.Name);
                }

                if (info.Version == null)
                {
                    // Версия — из той же сборки, что дала имя; иначе из единственной .gha
                    var nameKey = Normalize(info.Name);
                    var main = files.FirstOrDefault(x => Normalize(StripVersion(Path.GetFileNameWithoutExtension(x.path))) == nameKey).facts
                            ?? files.FirstOrDefault(x => string.Equals(FileName(x.facts), info.Name, StringComparison.OrdinalIgnoreCase)).facts
                            ?? (files.Count == 1 ? files[0].facts : null);
                    if (main != null)
                        info.Version = Clean(main.GhVersion) ?? Clean(main.InfoVersion) ?? Clean(main.AsmVersion);
                }

                // 9.27: в строке из Libraries объектов больше, чем сборок (ladybug 0.0.69: 1 .gha Ironbug.LBHB_Legacy и
                // 361 объект Ladybug + Honeybee) — строка названа по папке (без версии), имя сборки и её версия — в карточке.
                // Большинство объектов на вкладке самого плагина, и сборка называется так же, — имя сборки остаётся (Ladybug).
                if (g.Source == "Libraries" && g.Folder != null && g.ObjectFiles.Count > g.Files.Count && !NamedByOwnTab(g, info.Name))
                {
                    var folder = StripVersion(g.Name);
                    if (!string.Equals(Normalize(folder), Normalize(info.Name), StringComparison.Ordinal))
                    {
                        info.AssemblyName = info.Version != null ? info.Name + " " + info.Version : info.Name;
                        info.Name = folder;
                        info.Version = VersionTailOf(g.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginStore.Log($"PluginNames {g.Key}: {ex.Message}");
            }
            if (string.IsNullOrWhiteSpace(info.Name)) info.Name = g.Name;
            Shorten(info);
            return info;
        }

        /// Вкладка большинства объектов совпадает с вкладкой компонентов самого плагина и с именем сборки без служебных слов.
        /// Одной вкладки мало: у Ironbug.LBHB_Legacy в папке ladybug 0.0.69 вкладка тоже общая с объектами (HB-Legacy).
        static bool NamedByOwnTab(PluginGroup g, string name)
        {
            var tab = MajorityCategory(g.ObjectFiles)?.Trim();
            return !string.IsNullOrEmpty(tab) && Normalize(StripServiceWords(name)) == Normalize(tab) &&
                   g.Files.Any(f => f.EndsWith(".gha", StringComparison.OrdinalIgnoreCase) && !PluginChecker.IsInactiveTargetFolder(f) &&
                                    ComponentTabs(f).Contains(tab));
        }

        /// 9.25: служебное слово в конце названия не показывается, полное название остаётся для карточки и поиска.
        static void Shorten(Info info)
        {
            var shortName = StripServiceWords(info.Name);
            if (!string.Equals(shortName, info.Name, StringComparison.Ordinal))
            {
                info.FullName = info.Name;
                info.Name = shortName;
            }
        }

        /// Название набора объектов для подстроки «Объекты · …»: вкладка большинства его .ghuser, иначе имя папки без
        /// версии и служебных слов; у .ghuser из корня UserObjects — их вкладка.
        public static string SetName(ObjectSet set)
        {
            if (set.Key.StartsWith(PluginStore.UserObjectsLabel + "|:", StringComparison.Ordinal))
                return set.Name.Length > 0 ? set.Name : PluginStore.UserObjectsLabel;
            var name = set.Source == PluginStore.UserObjectsLabel ? MajorityCategory(set.Files) ?? StripVersion(set.Name) : StripVersion(set.Name);
            return StripServiceWords(name);
        }

        // 9.25: служебное слово в конце — «Components», «Component», «Grasshopper», «GH» — через разделитель
        // (пробел, «_», «-», «.»; без учёта регистра) или слитно с заглавной буквы после строчной («LadybugGrasshopper»).
        // «MeshEdit-Components» → «MeshEdit», «LadybugGrasshopper» → «Ladybug», «Owl.GH» → «Owl». Ничего не осталось — не трогаем.
        static readonly Regex ServiceTail = new Regex(
            @"^(?<name>.*?[^\s_\-\.])(?:[\s_\-\.]+(?i:components|component|grasshopper|gh)|(?<=[\p{Ll}\d])(?:Components|Component|Grasshopper|GH))$",
            RegexOptions.Compiled);

        public static string StripServiceWords(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            var result = name.Trim();
            for (int i = 0; i < 3; i++)                      // «X-GH-Components» → «X-GH» → «X»
            {
                var m = ServiceTail.Match(result);
                if (!m.Success) break;
                var shorter = StripVersion(m.Groups["name"].Value.Trim());
                if (shorter.Length < 1) break;
                result = shorter;
            }
            return result;
        }

        /// Версия из конца имени папки («ladybug 0.0.69» → «0.0.69»), иначе null.
        static string VersionTailOf(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var stripped = StripVersion(name);
            if (stripped.Length >= name.Trim().Length) return null;
            var tail = name.Trim().Substring(stripped.Length).TrimStart(' ', '_', '-', '.', 'v', 'V').Trim();
            return tail.Length > 0 ? tail : null;
        }

        static string Normalize(string name) =>
            new string((name ?? "").Where(ch => ch != ' ' && ch != '_' && ch != '-').ToArray()).ToLowerInvariant();

        static string FileName(FileInfoCache f) =>
            !string.IsNullOrWhiteSpace(f.GhName) ? f.GhName : !string.IsNullOrWhiteSpace(f.Title) ? f.Title : f.Product;

        /// Одно имя на все файлы (без учёта регистра); несколько разных или ни одного — null.
        static string Single(IEnumerable<string> names)
        {
            var list = names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim())
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return list.Count == 1 ? list[0] : null;
        }

        static string Clean(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return null;
            var v = version.Trim();
            int plus = v.IndexOf('+');                 // 1.2.3+commit → 1.2.3
            if (plus > 0) v = v.Substring(0, plus);
            return v == "0.0.0.0" || v == "0.0" || v == "1.0.0.0" ? null : v;
        }

        /// Версия пакета — имя папки активной версии: packages\8.0\<пакет>\<версия>\...
        static string PackageVersion(PluginGroup g)
        {
            if (g.VersionFolder != null) return Path.GetFileName(g.VersionFolder);
            if (g.Folder == null) return null;
            var file = g.Files.Concat(g.ObjectFiles).FirstOrDefault();
            if (file == null) return null;
            var rel = FileUtil.RelativePath(g.Folder, file);
            var first = rel.Split(Path.DirectorySeparatorChar)[0];
            return first == rel ? null : first;
        }

        // В конце имени: разделитель (пробел, «_», «-», «.») или «v», затем цифра — и всё до конца.
        // «Bison_v0.90x» → «Bison», «Bowerbird 2.8.0» → «Bowerbird», «Mosquito-2.0_-Jan-2026» → «Mosquito»,
        // «DecodingSpaces 2021.10.11» → «DecodingSpaces». Цифры внутри слова («K2Engineering») не трогаются.
        static readonly Regex VersionTail = new Regex(@"^(?<name>.*?[^\s_\-\.])(?:[\s_\-\.]+[vV]?|[\s_\-\.]*[vV])\d[\w\.\-\s()]*$", RegexOptions.Compiled);

        public static string StripVersion(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            var m = VersionTail.Match(name.Trim());
            if (!m.Success) return name.Trim();
            var result = m.Groups["name"].Value.Trim();
            return result.Length >= 2 ? result : name.Trim();
        }

        // Явная версия: начинается с «v» или содержит точку между цифрами
        static readonly Regex ExplicitVersion = new Regex(@"^[\s_\-\.]*[vV]\d|\d\.\d", RegexOptions.Compiled);

        /// Имя пакета без версии в конце, если это явно версия: «WiresRenderer 1.4.5» → «WiresRenderer», «Bisonv090x» → «Bison».
        /// Просто число может быть частью имени («telepathy-2» — отдельный пакет) и остаётся.
        public static string StripPackageVersion(string name)
        {
            var stripped = StripVersion(name);
            return string.IsNullOrWhiteSpace(name) || ExplicitVersion.IsMatch(name.Trim().Substring(stripped.Length)) ? stripped : name.Trim();
        }

        /// Вкладка Grasshopper, на которой лежит больше половины этих .ghuser; иначе null.
        public static string MajorityCategory(IList<string> objectFiles)
        {
            if (objectFiles == null || objectFiles.Count == 0) return null;
            var top = objectFiles.Select(GhUserCategory).Where(c => !string.IsNullOrEmpty(c))
                                 .GroupBy(c => c, StringComparer.OrdinalIgnoreCase)
                                 .OrderByDescending(x => x.Count()).FirstOrDefault();
            return top != null && top.Count() * 2 > objectFiles.Count ? top.Key : null;
        }

        // ---------- Вкладки компонентов в .gha ----------

        static readonly Dictionary<string, (DateTime time, long length, HashSet<string> tabs)> _tabs =
            new Dictionary<string, (DateTime, long, HashSet<string>)>(StringComparer.OrdinalIgnoreCase);

        /// Вкладки Grasshopper, на которых плагин размещает свои компоненты и параметры (без учёта регистра).
        /// Читается из IL конструкторов, код плагина не выполняется: компонент вызывает базовый конструктор
        /// GH_Component / GH_Param (name, nickname, description, category, subcategory, ...) — вкладка = 4-я строка.
        /// Строка берётся, если это литерал (константы компилятор подставляет так же), статическое поле,
        /// которому в статическом конструкторе присвоен литерал, или свойство, которое просто возвращает литерал.
        /// Вычисляемые значения не читаются. Пустой набор — не удалось или вкладок нет.
        public static HashSet<string> ComponentTabs(string path)
        {
            var empty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var fi = new FileInfo(File.Exists(path) ? path : path + PluginStore.OffSuffix);
                if (!fi.Exists) return empty;
                lock (_tabs)
                    if (_tabs.TryGetValue(path, out var c) && c.time == fi.LastWriteTimeUtc && c.length == fi.Length) return c.tabs;
                HashSet<string> tabs;
                try { tabs = ReadTabs(fi.FullName); }
                catch { tabs = empty; }
                lock (_tabs) _tabs[path] = (fi.LastWriteTimeUtc, fi.Length, tabs);
                return tabs;
            }
            catch { return empty; }
        }

        static HashSet<string> ReadTabs(string path)
        {
            var tabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var pe = new PEReader(fs))
            {
                if (!pe.HasMetadata) return tabs;
                var md = pe.GetMetadataReader();

                // Статические поля со строкой из статического конструктора: ldstr "x"; stsfld F
                var fieldLiterals = new Dictionary<EntityHandle, string>();
                foreach (var th in md.TypeDefinitions)
                    foreach (var mh in md.GetTypeDefinition(th).GetMethods())
                    {
                        var m = md.GetMethodDefinition(mh);
                        if (!md.StringComparer.Equals(m.Name, ".cctor") || m.RelativeVirtualAddress == 0) continue;
                        string last = null;
                        foreach (var (op, operand, at) in Il(pe, m))
                        {
                            if (op == 0x72) { last = md.GetUserString(MetadataTokens.UserStringHandle(operand & 0x00FFFFFF)); continue; }
                            if (op == 0x80 && last != null) fieldLiterals[MetadataTokens.EntityHandle(operand)] = last;   // stsfld
                            last = null;
                        }
                    }

                // Свойства-геттеры, которые просто возвращают литерал (static или instance — значение то же)
                var getterLiterals = new Dictionary<EntityHandle, string>();
                string GetterLiteral(EntityHandle h)
                {
                    if (h.Kind != HandleKind.MethodDefinition) return null;
                    if (getterLiterals.TryGetValue(h, out var v)) return v;
                    var m = md.GetMethodDefinition((MethodDefinitionHandle)h);
                    v = md.GetString(m.Name).StartsWith("get_", StringComparison.Ordinal) ? LiteralReturn(pe, md, m) : null;
                    getterLiterals[h] = v;
                    return v;
                }

                foreach (var th in md.TypeDefinitions)
                {
                    var td = md.GetTypeDefinition(th);
                    if (td.BaseType.IsNil) continue;
                    foreach (var mh in td.GetMethods())
                    {
                        var m = md.GetMethodDefinition(mh);
                        if (!md.StringComparer.Equals(m.Name, ".ctor") || m.RelativeVirtualAddress == 0) continue;
                        // Простая модель стека: известные строки и «что-то»; любая другая инструкция стек сбрасывает
                        var stack = new List<string>();
                        const string Unknown = "\0?";
                        // Геттер, который возвращает литерал: у статического значение добавляется, у экземпляра заменяет объект
                        void PushGetter(EntityHandle target)
                        {
                            var lit = GetterLiteral(target);
                            if (lit == null) { stack.Clear(); return; }
                            var kind = GetterKind(md, target);
                            if (kind == 1) stack.Add(lit);
                            else if (kind == 2 && stack.Count > 0) stack[stack.Count - 1] = lit;
                            else stack.Clear();
                        }
                        foreach (var (op, operand, at) in Il(pe, m))
                        {
                            switch (op)
                            {
                                case 0x72:                                                     // ldstr
                                    stack.Add(md.GetUserString(MetadataTokens.UserStringHandle(operand & 0x00FFFFFF)));
                                    break;
                                case 0x7E:                                                     // ldsfld
                                    stack.Add(fieldLiterals.TryGetValue(MetadataTokens.EntityHandle(operand), out var fv) ? fv : Unknown);
                                    break;
                                case 0x00:                                                     // nop
                                    break;
                                case 0x02: case 0x03: case 0x04: case 0x05: case 0x0E:         // ldarg
                                case 0x06: case 0x07: case 0x08: case 0x09: case 0x11:         // ldloc
                                case 0x14:                                                     // ldnull
                                case 0x15: case 0x16: case 0x17: case 0x18: case 0x19: case 0x1A:
                                case 0x1B: case 0x1C: case 0x1D: case 0x1E: case 0x1F: case 0x20:   // ldc.i4
                                    stack.Add(Unknown);
                                    break;
                                case 0x28:                                                     // call
                                {
                                    var target = MetadataTokens.EntityHandle(operand);
                                    if (IsBaseCtorWithFiveStrings(md, target, td.BaseType, out int count))
                                    {
                                        if (stack.Count >= count + 1)                          // + this
                                        {
                                            var args = stack.Skip(stack.Count - count).ToList();
                                            var tab = args[3];
                                            if (tab != null && tab != Unknown && tab.Trim().Length > 0) tabs.Add(tab.Trim());
                                        }
                                        stack.Clear();
                                    }
                                    else PushGetter(target);
                                    break;
                                }
                                case 0x6F:                                                     // callvirt
                                    PushGetter(MetadataTokens.EntityHandle(operand));
                                    break;
                                default:
                                    stack.Clear();
                                    break;
                            }
                        }
                    }
                }
            }
            return tabs;
        }

        /// Вызов конструктора базового класса, у которого первые пять параметров — строки.
        static bool IsBaseCtorWithFiveStrings(MetadataReader md, EntityHandle method, EntityHandle baseType, out int paramCount)
        {
            paramCount = 0;
            BlobHandle sig;
            EntityHandle parent;
            if (method.Kind == HandleKind.MemberReference)
            {
                var mr = md.GetMemberReference((MemberReferenceHandle)method);
                if (!md.StringComparer.Equals(mr.Name, ".ctor")) return false;
                parent = mr.Parent; sig = mr.Signature;
            }
            else if (method.Kind == HandleKind.MethodDefinition)
            {
                var m = md.GetMethodDefinition((MethodDefinitionHandle)method);
                if (!md.StringComparer.Equals(m.Name, ".ctor")) return false;
                parent = m.GetDeclaringType(); sig = m.Signature;
            }
            else return false;
            if (parent != baseType) return false;
            var br = md.GetBlobReader(sig);
            var header = br.ReadSignatureHeader();
            if (header.IsGeneric) br.ReadCompressedInteger();
            paramCount = br.ReadCompressedInteger();
            if (paramCount < 5) return false;
            if (br.ReadSignatureTypeCode() != SignatureTypeCode.Void) return false;
            for (int i = 0; i < 5; i++)
                if (br.ReadSignatureTypeCode() != SignatureTypeCode.String) return false;
            return true;
        }

        /// Метод без параметров: 1 — статический, 2 — экземпляра; 0 — с параметрами или не определён в этой сборке.
        static int GetterKind(MetadataReader md, EntityHandle method)
        {
            if (method.Kind != HandleKind.MethodDefinition) return 0;
            var m = md.GetMethodDefinition((MethodDefinitionHandle)method);
            var br = md.GetBlobReader(m.Signature);
            var header = br.ReadSignatureHeader();
            if (header.IsGeneric) br.ReadCompressedInteger();
            if (br.ReadCompressedInteger() != 0) return 0;
            return header.IsInstance ? 2 : 1;
        }

        /// Инструкции IL метода: код операции (для префикса 0xFE — 0xFE00 + второй байт), 4-байтный операнд (токен
        /// или число; у коротких операндов — 0), смещение. Неизвестный код — конец разбора.
        static IEnumerable<(int op, int operand, int at)> Il(PEReader pe, MethodDefinition m)
        {
            byte[] il;
            try { il = pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes(); }
            catch { return Array.Empty<(int, int, int)>(); }
            return IlReader.Walk(il);
        }

        // ---------- Вкладка Grasshopper в .ghuser ----------

        static readonly Dictionary<string, (DateTime time, long length, string category)> _categories =
            new Dictionary<string, (DateTime, long, string)>(StringComparer.OrdinalIgnoreCase);
        static readonly byte[] CategoryItem = { 0x08, (byte)'C', (byte)'a', (byte)'t', (byte)'e', (byte)'g', (byte)'o', (byte)'r', (byte)'y',
                                                0xFF, 0xFF, 0xFF, 0xFF, 0x0A, 0x00, 0x00, 0x00 };

        /// Вкладка Grasshopper (Category), на которой появляется пользовательский объект; null — не удалось прочитать.
        /// .ghuser — архив Grasshopper (GH_IO), обычно сжатый deflate; элемент Category лежит в первых сотнях байт:
        /// имя элемента, индекс -1, тип 10 (строка), строка .NET (длина 7-битным числом + UTF-8). GH_IO.dll не нужна.
        public static string GhUserCategory(string path)
        {
            try
            {
                var fi = new FileInfo(File.Exists(path) ? path : path + PluginStore.OffSuffix);
                if (!fi.Exists) return null;
                lock (_categories)
                    if (_categories.TryGetValue(path, out var c) && c.time == fi.LastWriteTimeUtc && c.length == fi.Length) return c.category;

                var head = new byte[2048];
                int n;
                using (var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var first = new byte[11];
                    int got = fs.Read(first, 0, first.Length);
                    fs.Position = 0;
                    bool plain = got == 11 && first[0] == 0x0A && System.Text.Encoding.ASCII.GetString(first, 1, 10) == "UserObject";
                    using (var src = plain ? (Stream)fs : new DeflateStream(fs, CompressionMode.Decompress, true))
                        n = ReadUpTo(src, head);
                }
                var category = ParseCategory(head, n);
                lock (_categories) _categories[path] = (fi.LastWriteTimeUtc, fi.Length, category);
                return category;
            }
            catch { return null; }
        }

        static int ReadUpTo(Stream s, byte[] buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int r = s.Read(buffer, total, buffer.Length - total);
                if (r <= 0) break;
                total += r;
            }
            return total;
        }

        static string ParseCategory(byte[] data, int length)
        {
            for (int i = 0; i + CategoryItem.Length < length; i++)
            {
                int k = 0;
                while (k < CategoryItem.Length && data[i + k] == CategoryItem[k]) k++;
                if (k < CategoryItem.Length) continue;
                int p = i + CategoryItem.Length, len = 0, shift = 0;
                while (p < length && shift < 35)
                {
                    byte b = data[p++];
                    len |= (b & 0x7F) << shift;
                    if ((b & 0x80) == 0) break;
                    shift += 7;
                }
                if (len <= 0 || len > 200 || p + len > length) return null;
                var text = System.Text.Encoding.UTF8.GetString(data, p, len).Trim();
                return text.Length > 0 ? text : null;
            }
            return null;
        }

        // ---------- Метаданные файла ----------

        static FileInfoCache Facts(string path)
        {
            try
            {
                var fi = new FileInfo(File.Exists(path) ? path : path + PluginStore.OffSuffix);
                if (!fi.Exists) return null;
                lock (_cache)
                    if (_cache.TryGetValue(path, out var c) && c.Time == fi.LastWriteTimeUtc && c.Length == fi.Length) return c;
                var facts = ReadFile(fi.FullName);
                facts.Time = fi.LastWriteTimeUtc;
                facts.Length = fi.Length;
                lock (_cache) _cache[path] = facts;
                return facts;
            }
            catch { return null; }
        }

        static FileInfoCache ReadFile(string path)
        {
            var facts = new FileInfoCache();
            var bytes = File.ReadAllBytes(path);
            using (var pe = new PEReader(ImmutableArray.Create(bytes)))
            {
                if (!pe.HasMetadata) return facts;
                var md = pe.GetMetadataReader();
                if (md.IsAssembly)
                {
                    var ad = md.GetAssemblyDefinition();
                    facts.AsmVersion = ad.Version?.ToString();
                    foreach (var h in ad.GetCustomAttributes())
                    {
                        var ca = md.GetCustomAttribute(h);
                        var type = AttributeTypeName(md, ca);
                        if (type == "System.Reflection.AssemblyTitleAttribute") facts.Title = StringArg(md, ca);
                        else if (type == "System.Reflection.AssemblyProductAttribute") facts.Product = StringArg(md, ca);
                        else if (type == "System.Reflection.AssemblyInformationalVersionAttribute") facts.InfoVersion = StringArg(md, ca);
                    }
                }

                // Класс-наследник Grasshopper.Kernel.GH_AssemblyInfo: свойства Name и Version
                foreach (var th in md.TypeDefinitions)
                {
                    var td = md.GetTypeDefinition(th);
                    if (td.BaseType.Kind != HandleKind.TypeReference) continue;
                    var tr = md.GetTypeReference((TypeReferenceHandle)td.BaseType);
                    if (!md.StringComparer.Equals(tr.Name, "GH_AssemblyInfo") ||
                        !md.StringComparer.Equals(tr.Namespace, "Grasshopper.Kernel")) continue;
                    foreach (var mh in td.GetMethods())
                    {
                        var m = md.GetMethodDefinition(mh);
                        if (md.StringComparer.Equals(m.Name, "get_Name")) facts.GhName = LiteralReturn(pe, md, m);
                        else if (md.StringComparer.Equals(m.Name, "get_Version")) facts.GhVersion = LiteralReturn(pe, md, m);
                    }
                    break;
                }
            }
            return facts;
        }

        static string StringArg(MetadataReader md, CustomAttribute ca)
        {
            try
            {
                var br = md.GetBlobReader(ca.Value);
                return br.ReadUInt16() == 1 ? br.ReadSerializedString() : null;
            }
            catch { return null; }
        }

        static string AttributeTypeName(MetadataReader md, CustomAttribute ca)
        {
            EntityHandle type;
            if (ca.Constructor.Kind == HandleKind.MemberReference)
                type = md.GetMemberReference((MemberReferenceHandle)ca.Constructor).Parent;
            else if (ca.Constructor.Kind == HandleKind.MethodDefinition)
                type = md.GetMethodDefinition((MethodDefinitionHandle)ca.Constructor).GetDeclaringType();
            else
                return null;
            if (type.Kind == HandleKind.TypeReference)
            {
                var tr = md.GetTypeReference((TypeReferenceHandle)type);
                return md.GetString(tr.Namespace) + "." + md.GetString(tr.Name);
            }
            return null;
        }

        /// Строка, которую метод просто возвращает: в теле ровно один ldstr и нет вызовов и чтения полей
        /// (допускаются nop, stloc/ldloc, переходы — так выглядит отладочная сборка). Иначе null.
        static string LiteralReturn(PEReader pe, MetadataReader md, MethodDefinition m)
        {
            try
            {
                if (m.RelativeVirtualAddress == 0) return null;
                var il = pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes();
                if (il == null || il.Length > 64) return null;
                string literal = null;
                int i = 0;
                while (i < il.Length)
                {
                    byte op = il[i++];
                    switch (op)
                    {
                        case 0x00:                                     // nop
                        case 0x02:                                     // ldarg.0
                        case 0x06: case 0x07: case 0x08: case 0x09:    // ldloc.0-3
                        case 0x0A: case 0x0B: case 0x0C: case 0x0D:    // stloc.0-3
                        case 0x2A:                                     // ret
                            break;
                        case 0x2B:                                     // br.s
                        case 0x11: case 0x13:                          // ldloc.s, stloc.s
                            i += 1;
                            break;
                        case 0x38:                                     // br
                            i += 4;
                            break;
                        case 0x72:                                     // ldstr
                            if (literal != null || i + 4 > il.Length) return null;
                            int token = BitConverter.ToInt32(il, i);
                            i += 4;
                            literal = md.GetUserString(MetadataTokens.UserStringHandle(token & 0x00FFFFFF));
                            break;
                        default:
                            return null;                               // вызов, чтение поля, вычисление — не литерал
                    }
                }
                return string.IsNullOrWhiteSpace(literal) ? null : literal.Trim();
            }
            catch { return null; }
        }
    }

    /// Разбор байтов IL по инструкциям (только длины операндов, без выполнения): код операции
    /// (для префикса 0xFE — 0xFE00 + второй байт), 4-байтный операнд (токен или число; у коротких — 0), смещение.
    /// Неизвестная или обрезанная инструкция — конец разбора.
    internal static class IlReader
    {
        public static IEnumerable<(int op, int operand, int at)> Walk(byte[] il)
        {
            if (il == null) yield break;
            int i = 0;
            while (i < il.Length)
            {
                int at = i;
                int op = il[i++];
                int size;
                if (op == 0xFE)
                {
                    if (i >= il.Length) yield break;
                    int op2 = il[i++];
                    op = 0xFE00 | op2;
                    switch (op2)
                    {
                        case 0x06: case 0x07: case 0x15: case 0x16: case 0x1C: size = 4; break;
                        case 0x09: case 0x0A: case 0x0B: case 0x0C: case 0x0D: case 0x0E: size = 2; break;
                        case 0x12: case 0x19: size = 1; break;
                        default: size = 0; break;
                    }
                }
                else if (op == 0x45)                                           // switch
                {
                    if (i + 4 > il.Length) yield break;
                    int n = BitConverter.ToInt32(il, i);
                    if (n < 0 || n > 100000) yield break;
                    size = 4 + n * 4;
                }
                else if ((op >= 0x0E && op <= 0x13) || op == 0x1F || (op >= 0x2B && op <= 0x37) || op == 0xDE) size = 1;
                else if (op == 0x21 || op == 0x23) size = 8;
                else if (op == 0x20 || op == 0x22 || op == 0x27 || op == 0x28 || op == 0x29 || (op >= 0x38 && op <= 0x44) ||
                         (op >= 0x6F && op <= 0x75) || op == 0x79 || (op >= 0x7B && op <= 0x81) || op == 0x8C || op == 0x8D ||
                         op == 0x8F || (op >= 0xA3 && op <= 0xA5) || op == 0xC2 || op == 0xC6 || op == 0xD0 || op == 0xDD) size = 4;
                else size = 0;
                if (i + size > il.Length) yield break;
                int operand = size == 4 ? BitConverter.ToInt32(il, i) : size == 1 ? il[i] : 0;
                i += size;
                yield return (op, operand, at);
            }
        }
    }
}
