#!/usr/bin/env python3
"""
Pre-commit validation for the things a C# compiler cannot catch until too late,
and the things it catches with a message that does not name the real cause.

Run:  python tools/validate.py

Checks:
  1. Every XML-family file parses (catches '--' in comments, duplicate
     attributes, unclosed tags). MSBuild reports these as MSB4025 during
     *clean*, long before it mentions your .csproj.
  2. Batch files have CRLF endings and every goto resolves.
  3. XAML x:Class matches its code-behind namespace and class.
  4. XAML pack URIs match the csproj AssemblyName.
  5. Every DynamicResource key in XAML is registered by ThemeResourceBuilder.

Exit code is non-zero on any failure, so this can gate a commit hook or CI.
"""
import glob
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
failures = []


def fail(msg):
    failures.append(msg)
    print(f"  FAIL {msg}")


def ok(msg):
    print(f"  OK   {msg}")


def check_xml():
    print("\n[1] XML/JSON well-formedness")
    # Include every XML-family file the .NET / Android build parses strictly.
    # AndroidManifest.xml (a plain .xml) and .targets/.manifest were previously
    # unchecked, which let a '--'-in-comment slip through to the Android build
    # (illegal XML: a comment may not contain '--'). ET.parse rejects that, so
    # widening the glob is the whole fix.
    patterns = ["**/*.csproj", "**/*.props", "**/*.targets", "**/*.xaml",
                "**/*.svg", "**/*.config", "**/*.xml", "**/*.manifest"]
    files = []
    for p in patterns:
        files.extend(glob.glob(os.path.join(ROOT, p), recursive=True))
    for f in sorted(files):
        if os.sep + "obj" + os.sep in f or os.sep + "bin" + os.sep in f:
            continue
        rel = os.path.relpath(f, ROOT)
        try:
            ET.parse(f)
            ok(rel)
        except ET.ParseError as e:
            fail(f"{rel}: {e}")
    for f in glob.glob(os.path.join(ROOT, "*.json")):
        rel = os.path.relpath(f, ROOT)
        try:
            json.load(open(f, encoding="utf-8"))
            ok(rel)
        except Exception as e:
            fail(f"{rel}: {e}")


def check_batch():
    print("\n[2] Batch files")
    for f in glob.glob(os.path.join(ROOT, "*.bat")):
        rel = os.path.relpath(f, ROOT)
        raw = open(f, "rb").read()
        # cmd.exe parses line-by-line; LF-only endings break labels and goto.
        lf_only = raw.count(b"\n") - raw.count(b"\r\n")
        if lf_only > 0:
            fail(f"{rel}: {lf_only} LF-only line endings (needs CRLF)")
        else:
            ok(f"{rel}: CRLF")

        src = raw.decode("utf-8", errors="replace")
        # Strip REM lines first: prose mentioning "goto" is not a jump, and
        # matching it produces false failures on the script's own comments.
        code = "\n".join(
            l for l in src.splitlines()
            if not l.strip().lower().startswith("rem")
        )
        # Both spellings. Batch accepts `goto fail` and `goto :fail`, and this
        # check only ever matched the first: \w does not match a colon, so the
        # match died at it and the whole jump went unseen. It had been passing
        # vacuously on every `goto :label` in the script.
        #
        # CALL targets matter too, and were never checked at all -- a typo in
        # `call :restore_user_files` would silently do nothing at runtime, which
        # for that particular routine means quietly not restoring the user's
        # settings.
        gotos = {g.lower() for g in re.findall(r"goto\s+:?(\w+)", code, re.I)}
        calls = {c.lower() for c in re.findall(r"call\s+:(\w+)", code, re.I)}

        # :eof is a cmd built-in, not a label anyone declares.
        targets = (gotos | calls) - {"eof"}

        labels = {l.lower() for l in re.findall(r"^\s*:(\w+)", code, re.M)}
        missing = targets - labels
        if missing:
            fail(f"{rel}: unresolved goto/call targets {sorted(missing)}")
        else:
            ok(f"{rel}: all {len(targets)} goto/call targets resolve")

        # Labels inside a parenthesised block are unreachable: cmd parses the
        # block as one statement, so jumping out abandons it. This fails at
        # runtime, mid-build, with no error message.
        depth = 0
        inside = []
        for i, line in enumerate(code.splitlines(), 1):
            if re.match(r"^\s*:\w+", line) and depth > 0:
                inside.append(f"line {i}: {line.strip()}")
            depth += line.count("(") - line.count(")")
            depth = max(depth, 0)
        if inside:
            fail(f"{rel}: labels inside a block (unreachable): {inside}")
        else:
            ok(f"{rel}: no labels inside blocks")

        # `choice` errorlevel tests must descend. `if errorlevel 1` matches ANY
        # value >= 1, so testing 1 before 2 silently treats every answer as the
        # first option.
        for m in re.finditer(r"choice\s+/c\s+(\w+)", code, re.I):
            after = code[m.end():m.end() + 600]
            tests = [int(x) for x in re.findall(r"if errorlevel (\d+)", after)]
            if tests and tests != sorted(tests, reverse=True):
                fail(f"{rel}: choice errorlevel tests not descending: {tests}")
            elif tests:
                ok(f"{rel}: choice /c {m.group(1)} tests descend {tests}")

        # set /p is unreliable when the script is launched from PowerShell:
        # the keystroke can be buffered by the host and never reach stdin.
        for i, line in enumerate(code.splitlines(), 1):
            if re.search(r"set\s+/p", line, re.I):
                fail(f"{rel}: line {i} uses `set /p` (unreliable under a "
                     f"PowerShell host; use `choice`)")


def check_xaml_classes():
    print("\n[3] XAML x:Class <-> code-behind")
    for f in sorted(glob.glob(os.path.join(ROOT, "**/*.xaml"), recursive=True)):
        if os.sep + "obj" + os.sep in f:
            continue
        rel = os.path.relpath(f, ROOT)
        src = open(f, encoding="utf-8").read()
        m = re.search(r'x:Class="([\w.]+)"', src)
        if not m:
            continue  # resource dictionary
        cb = f + ".cs"
        if not os.path.exists(cb):
            fail(f"{rel}: declares x:Class but has no code-behind")
            continue
        s2 = open(cb, encoding="utf-8").read()
        ns = re.search(r"namespace ([\w.]+);", s2)
        cls = re.search(r"public partial class (\w+)", s2)
        if not ns or not cls:
            fail(f"{rel}: code-behind missing namespace or partial class")
            continue
        expected = f"{ns.group(1)}.{cls.group(1)}"
        if m.group(1) != expected:
            fail(f"{rel}: x:Class={m.group(1)} but code-behind is {expected}")
        else:
            ok(f"{rel}: {expected}")


def check_pack_uris():
    print("\n[4] Pack URIs <-> AssemblyName")
    csproj = os.path.join(ROOT, "QuizBuilder.App", "QuizBuilder.App.csproj")
    if not os.path.exists(csproj):
        print("  --   App project not present, skipping")
        return
    asm = re.search(r"<AssemblyName>([\w.]+)</AssemblyName>", open(csproj, encoding="utf-8").read())
    if not asm:
        fail("csproj has no explicit AssemblyName")
        return
    name = asm.group(1)
    found = 0
    for f in glob.glob(os.path.join(ROOT, "**/*.xaml"), recursive=True):
        if os.sep + "obj" + os.sep in f:
            continue
        for uri in re.findall(r'Source="/([\w.]+);component', open(f, encoding="utf-8").read()):
            found += 1
            if uri != name:
                fail(f"{os.path.relpath(f, ROOT)}: pack URI '{uri}' != AssemblyName '{name}'")
            else:
                ok(f"{os.path.relpath(f, ROOT)}: /{uri};component")
    if found == 0:
        print("  --   no pack URIs found")


def check_resource_keys():
    print("\n[5] DynamicResource keys registered")
    builder = os.path.join(ROOT, "QuizBuilder.App", "Theming", "ThemeResourceBuilder.cs")
    if not os.path.exists(builder):
        print("  --   ThemeResourceBuilder not present, skipping")
        return
    b = open(builder, encoding="utf-8").read()
    registered = set(re.findall(r'd\[\s*"([\w.]+)"\s*\]', b))
    for n in re.findall(r'AddColorPair\(d,\s*"(\w+)"', b):
        registered.add(f"Color.{n}")
        registered.add(f"Brush.{n}")

    # The OnboardingKit ships its own ResourceDictionary (Onboarding.xaml) that
    # ThemeResourceBuilder merges into the runtime dictionary. Keys it defines
    # (the Onb* styles and converters, plus its default Onb* brushes) are
    # therefore registered at runtime even though they aren't literal d["..."]
    # entries. Collect its x:Key definitions so they count as registered.
    kit = os.path.join(ROOT, "QuizBuilder.App", "Onboarding", "Onboarding.xaml")
    if os.path.exists(kit):
        registered |= set(re.findall(r'x:Key="([\w.]+)"', open(kit, encoding="utf-8").read()))

    for f in sorted(glob.glob(os.path.join(ROOT, "**/*.xaml"), recursive=True)):
        if os.sep + "obj" + os.sep in f:
            continue
        rel = os.path.relpath(f, ROOT)
        used = set(re.findall(r"\{DynamicResource\s+([\w.]+)\}", open(f, encoding="utf-8").read()))
        if not used:
            continue
        missing = used - registered
        if missing:
            fail(f"{rel}: unregistered keys {sorted(missing)}")
        else:
            ok(f"{rel}: {len(used)} keys resolve")


def check_static_resource_keys():
    """
    Every {StaticResource Key} in a view must resolve to an x:Key defined in the
    SAME file or in a ResourceDictionary that file merges. Unlike DynamicResource
    (resolved at runtime, missing key -> silent), a missing StaticResource throws
    a XamlParseException WHEN THE VIEW IS CONSTRUCTED -- which for a startup tab
    means the whole app dies before any window shows, with nothing logged. This
    compiles clean and no Core test touches a WPF view, so only this check (or a
    live launch) catches it. b55 shipped exactly this: ReviewView referenced
    {StaticResource Hint} it never defined, crashing the app at launch.
    """
    print("\n[13] StaticResource style keys resolve")

    views = os.path.join(ROOT, "QuizBuilder.App", "Views")
    if not os.path.isdir(views):
        print("  --   Views folder not present, skipping")
        return

    def keys_in(path):
        try:
            return set(re.findall(r'x:Key="([\w.]+)"', open(path, encoding="utf-8").read()))
        except OSError:
            return set()

    def merged_sources(text, base_dir):
        # Resolve <ResourceDictionary Source="..."/> paths referenced by the file,
        # including WPF pack URIs in both the pack://application:,,, form and the
        # "/AssemblyName;component/relative/path.xaml" form.
        out = set()
        for src in re.findall(r'<ResourceDictionary\b[^>]*\bSource="([^"]+)"', text):
            s = src
            s = re.sub(r"^pack://application:,,,/?", "", s)
            # Strip a leading "/Assembly;component/" (or ";component/") segment.
            s = re.sub(r"^/?[\w.]*;component/", "", s)
            s = s.lstrip("/")
            candidates = [
                os.path.normpath(os.path.join(base_dir, src)) if not os.path.isabs(src) else src,
                os.path.join(ROOT, "QuizBuilder.App", s),
                os.path.join(ROOT, s),
            ]
            for p in candidates:
                if os.path.exists(p):
                    out.add(p)
                    break
        return out

    for f in sorted(glob.glob(os.path.join(views, "**", "*.xaml"), recursive=True)):
        if os.sep + "obj" + os.sep in f:
            continue
        rel = os.path.relpath(f, ROOT)
        text = open(f, encoding="utf-8").read()

        used = set(re.findall(r'Style="\{StaticResource\s+([\w.]+)\}"', text))
        if not used:
            continue

        available = keys_in(f)
        for src in merged_sources(text, os.path.dirname(f)):
            available |= keys_in(src)

        missing = used - available
        if missing:
            fail(f"{rel}: StaticResource style(s) not defined locally or in a merged dictionary: {sorted(missing)}")
        else:
            ok(f"{rel}: {len(used)} StaticResource style ref(s) resolve")


def check_collating_assertions():
    """
    Assert.Contains/DoesNotContain(string, string) compare CULTURE-SENSITIVELY.
    Under ICU, control and formatting characters carry no collation weight, so
    a needle made only of them collates to the empty string and matches at
    position 0 of ANY haystack.

    Assert.DoesNotContain("\u0001", text) can therefore never pass, whatever the
    code does -- and Assert.Contains("\u0001", text) can never fail. Both are
    silently useless. The fix is a char predicate, which compares ordinally.
    """
    print("\n[10] String assertions with zero-weight needles")

    import unicodedata

    def zero_weight(text):
        if not text:
            return True
        return all(unicodedata.category(c) in ("Cc", "Cf", "Mn") for c in text)

    problems = []
    checked = 0

    for f in sorted(glob.glob(os.path.join(ROOT, "QuizBuilder.Tests", "*.cs"))):
        src = open(f, encoding="utf-8").read()
        rel = os.path.relpath(f, ROOT)

        for m in re.finditer(r'Assert\.(?:Contains|DoesNotContain)\("((?:[^"\\]|\\.)*)"', src):
            literal = m.group(1)
            try:
                resolved = literal.encode().decode("unicode_escape")
            except Exception:
                continue

            checked += 1
            if zero_weight(resolved):
                line = src[:m.start()].count("\n") + 1
                problems.append(
                    f"{rel}:{line}: needle {literal!r} has no collation weight -- "
                    "this assertion always matches. Use a char predicate.")

    if problems:
        for p_ in problems:
            fail(p_)
    else:
        ok(f"{checked} string assertion needle(s) carry collation weight")


def check_itemssource_types():
    """
    ItemsSource expects an IEnumerable. Bound to an int or a bool, WPF renders
    NOTHING and reports nothing -- the control is simply empty forever. Nothing
    else catches this: the binding path resolves, so check 6 is happy, and the
    XAML parses fine.
    """
    print("\n[9] ItemsSource bound to a collection")

    collection_hints = ("IEnumerable", "IReadOnlyList", "IList", "ICollection",
                        "ObservableCollection", "List<", "[]", "Array")
    problems = []
    checked = 0

    for xaml_path in sorted(glob.glob(os.path.join(ROOT, "**/*.xaml"), recursive=True)):
        if os.sep + "obj" + os.sep in xaml_path:
            continue

        xaml = open(xaml_path, encoding="utf-8").read()
        names = set(re.findall(r'ItemsSource="\{Binding ([\w.]+)[,}]', xaml))
        if not names:
            continue

        # Gather every property declaration in the App layer. A binding may
        # resolve against any ViewModel, so this is a name-based lookup rather
        # than a per-view one.
        props = {}
        for cs in glob.glob(os.path.join(ROOT, "QuizBuilder.App", "**", "*.cs"), recursive=True):
            if os.sep + "obj" + os.sep in cs:
                continue
            src = open(cs, encoding="utf-8").read()
            for m in re.finditer(r"public\s+([\w<>?\[\], ]+?)\s+(\w+)\s*(?:=>|\{\s*get)", src):
                props.setdefault(m.group(2), m.group(1).strip())

        rel = os.path.relpath(xaml_path, ROOT)
        for name in sorted(names):
            leaf = name.split(".")[-1]
            declared = props.get(leaf)
            if declared is None:
                continue        # resolved elsewhere (DataContext of a template)
            checked += 1
            if not any(h in declared for h in collection_hints):
                problems.append(f"{rel}: ItemsSource={name} is '{declared}', not a collection")

    if problems:
        for p_ in problems:
            fail(p_)
    else:
        ok(f"{checked} ItemsSource binding(s) resolve to collections")


def check_call_signatures():
    """
    Catches passing the WRONG TYPE to a Core interface method.

    Name-only checks pass happily on AddSection(sectionObject) when the real
    signature is AddSection(string) -- both are "a method called AddSection with
    one argument". This resolves the argument's declared type from nearby local
    variable declarations and compares it to the parameter type. Deliberately
    conservative: it only flags a mismatch it can prove, since a false alarm on
    every build would get the whole check ignored.
    """
    print("\n[8] Core interface call signatures")

    iface_dir = os.path.join(ROOT, "QuizBuilder.Core", "Interfaces")
    if not os.path.isdir(iface_dir):
        print("  --   no interfaces found")
        return

    # name -> list of param type lists (a name may be overloaded)
    sigs = {}
    for f in glob.glob(os.path.join(iface_dir, "*.cs")):
        src = open(f, encoding="utf-8").read()
        # Collapse multi-line signatures onto one line first.
        flat = re.sub(r"\s*\n\s*", " ", src)
        for m in re.finditer(r"(?:^|;|\}|\{)\s*([\w<>?\[\], ]+?)\s+(\w+)\(([^)]*)\)\s*;", flat):
            name, params = m.group(2), m.group(3).strip()
            ptypes = []
            for prm in re.split(r",(?![^<>()]*[>)])", params):
                prm = prm.strip()
                if not prm:
                    continue
                # strip default values, then take the type token
                prm = prm.split("=")[0].strip()
                parts = prm.split()
                if len(parts) >= 2:
                    ptypes.append(parts[-2])
            sigs.setdefault(name, []).append(ptypes)

    problems = []
    checked = 0

    for f in glob.glob(os.path.join(ROOT, "QuizBuilder.App", "**", "*.cs"), recursive=True):
        if os.sep + "obj" + os.sep in f:
            continue
        src = open(f, encoding="utf-8").read()
        rel = os.path.relpath(f, ROOT)

        # Local declarations: "var x = new Foo" / "Foo x = "
        local_types = {}
        for m in re.finditer(r"var\s+(\w+)\s*=\s*new\s+([\w<>]+)", src):
            local_types[m.group(1)] = m.group(2)
        for m in re.finditer(r"^\s*([A-Z][\w<>?]*)\s+(\w+)\s*=", src, re.M):
            local_types.setdefault(m.group(2), m.group(1))

        for m in re.finditer(r"_\w+\.(\w+)\(([^;]*?)\);", src, re.DOTALL):
            name, argstr = m.group(1), m.group(2).strip()
            if name not in sigs:
                continue

            args = [a.strip() for a in re.split(r",(?![^<>()]*[>)])", argstr) if a.strip()]
            checked += 1

            # Only judge a call whose arity matches exactly one overload.
            candidates = [p for p in sigs[name] if len(p) == len(args)]
            if len(candidates) != 1:
                continue

            for arg, ptype in zip(args, candidates[0]):
                if arg.startswith('"') or arg.startswith("$\""):
                    actual = "string"
                elif arg in local_types:
                    actual = local_types[arg]
                else:
                    continue

                base_p = ptype.rstrip("?")
                if actual == base_p:
                    continue

                # Compare only when BOTH types are ones we recognise. An
                # earlier version guarded with "both start uppercase" to avoid
                # false alarms -- which silently excluded every C# keyword
                # type, so passing a Section where a string was expected (the
                # exact bug this check exists for) sailed through. Capitalisation
                # is not a type system; use an explicit set.
                KNOWN = {"string", "int", "double", "bool", "Guid", "Section",
                         "Question", "QuizDocument", "ThemeTokens"}
                if actual in KNOWN and base_p in KNOWN:
                    problems.append(
                        f"{rel}: {name}({arg}) passes {actual}, expects {ptype}")

    if problems:
        for p_ in problems:
            fail(p_)
    else:
        ok(f"{checked} interface call(s) type-checked")


def check_markup_extensions():
    """
    A XAML attribute value whose first character is '{' is parsed as a markup
    extension. So Text="{{1}} here" throws XamlParseException at RUNTIME --
    the XML is perfectly well-formed, so nothing else catches it. The escape is
    a leading empty extension: Text="{}{{1}} here".
    """
    print("\n[7] XAML markup extension escaping")
    known = ("Binding", "StaticResource", "DynamicResource", "x:Type", "x:Null",
             "x:Static", "TemplateBinding", "RelativeSource", "MultiBinding",
             "x:Array", "x:Reference", "ThemeResource",
             # MAUI markup extensions (QuizBuilder.Player). Valid, and like the
             # WPF ones they legitimately begin an attribute value with '{'.
             "AppThemeBinding", "AppThemeResource", "OnPlatform", "OnIdiom",
             "DataTemplate", "FontImage")
    found = 0
    for f in sorted(glob.glob(os.path.join(ROOT, "**/*.xaml"), recursive=True)):
        if os.sep + "obj" + os.sep in f:
            continue
        rel = os.path.relpath(f, ROOT)
        problems = []
        for i, line in enumerate(open(f, encoding="utf-8").read().splitlines(), 1):
            for m in re.finditer(r'(\w+)="(\{[^"]*)"', line):
                val = m.group(2)
                if val.startswith("{}"):
                    continue
                inner = val[1:].lstrip()
                if any(inner.startswith(k) for k in known):
                    continue
                problems.append(f'line {i}: {m.group(1)}="{val[:40]}"')
        found += 1
        if problems:
            fail(f"{rel}: unescaped markup extension: {problems}")
        else:
            ok(f"{rel}")
    if found == 0:
        print("  --   no XAML found")


def check_attached_properties():
    """
    Attached properties resolve by NAME at runtime. If RegisterAttached("Foo")
    does not have matching GetFoo/SetFoo statics, XAML fails with an obscure
    XamlParseException at runtime -- the compiler never sees it.
    """
    print("\n[6] Attached property registration")
    found = 0
    for f in sorted(glob.glob(os.path.join(ROOT, "**/*.cs"), recursive=True)):
        if os.sep + "obj" + os.sep in f or os.sep + "bin" + os.sep in f:
            continue
        src = open(f, encoding="utf-8").read()
        regs = re.findall(r'RegisterAttached\(\s*"(\w+)"', src)
        if not regs:
            continue
        found += 1
        rel = os.path.relpath(f, ROOT)
        getters = set(re.findall(r"public static \w+\??\s+Get(\w+)\(", src))
        setters = set(re.findall(r"public static void Set(\w+)\(", src))
        fields = set(re.findall(r"DependencyProperty (\w+)Property\b", src))
        for name in regs:
            problems = []
            if name not in getters:
                problems.append(f"missing Get{name}")
            if name not in setters:
                problems.append(f"missing Set{name}")
            if name not in fields:
                problems.append(f"missing {name}Property field")
            if problems:
                fail(f"{rel}: RegisterAttached(\"{name}\") {', '.join(problems)}")
            else:
                ok(f"{rel}: {name}")
    if found == 0:
        print("  --   no attached properties found")


def check_datacontext_shadowing():
    """
    [11] An element must not set DataContext AND another {Binding} at once.

    Added after shipping a bug this would have caught. The results panel in
    TakeQuizWindow had:

        <ScrollViewer Visibility="{Binding IsSubmitted, ...}"
                      DataContext="{Binding Summary}">

    DataContext applies to the element's OWN bindings, so Visibility resolved
    IsSubmitted against Summary -- which is null until the quiz is submitted. A
    binding against a null context yields UnsetValue, the converter never runs,
    and Visibility falls back to its default of Visible. The entire results
    panel rendered on top of the question paper from the moment the window
    opened: an empty white card and two stray headings.

    Everything about it was individually valid, which is why every other check
    passed. The binding checker only asks "does some ViewModel have a member
    called IsSubmitted?" -- it does not ask which DataContext the binding
    actually resolves against. Real scope resolution needs a XAML-aware tree
    walker and type knowledge this has no compiler to provide. But THIS shape is
    mechanical and unambiguous: put the DataContext on a child, or source the
    other binding explicitly.
    """
    print("\n[11] DataContext shadowing")

    pattern = re.compile(r"<(\w[\w.]*)\s([^>]*?)/?>", re.DOTALL)
    found = 0

    for f in sorted(glob.glob(os.path.join(ROOT, "**/*.xaml"), recursive=True)):
        rel = os.path.relpath(f, ROOT)
        text = open(f, encoding="utf-8").read()

        for match in pattern.finditer(text):
            attrs = match.group(2)

            if 'DataContext="{Binding' not in attrs:
                continue

            others = [a for a in re.findall(r"(\w+)=\"\{Binding", attrs) if a != "DataContext"]
            if not others:
                continue

            found += 1
            line = text[: match.start()].count("\n") + 1
            fail(f"{rel}:{line}: <{match.group(1)}> sets DataContext and {others} "
                 f"on the same element; {others} will resolve against the new context")

    if not found:
        ok("no element sets DataContext alongside another binding")


def check_deterministic_newlines():
    """
    [12] No platform-dependent newline in a Core data transform.

    Added after a test on Windows caught what Linux could not: ToPlainText used
    StringBuilder.AppendLine(), which appends Environment.NewLine -- "\r\n" on
    Windows, "\n" on Linux. The output is compared, may land in an Excel cell or
    a window title, and the app is portable, so it must be byte-identical on
    every platform. Building only on Linux made the bug invisible here.

    AppendLine()/Environment.NewLine are fine in the HTML and Word exporters:
    whitespace between block tags is ignored by the consuming parser. Those two
    files are allowlisted. Anywhere else in Core, a nondeterministic newline in
    a string that gets compared or stored is a portability bug.
    """
    print("\n[12] Deterministic newlines in Core")

    allow = {"HtmlExporter.cs", "WordExporter.cs"}
    found = 0

    for f in sorted(glob.glob(os.path.join(ROOT, "QuizBuilder.Core/**/*.cs"), recursive=True)):
        name = os.path.basename(f)
        if name in allow:
            continue

        rel = os.path.relpath(f, ROOT)
        code = open(f, encoding="utf-8").read()

        # Strip comments so the explanatory text above ToPlainText does not trip it.
        stripped = re.sub(r"//.*", "", code)
        stripped = re.sub(r"/\*.*?\*/", "", stripped, flags=re.DOTALL)

        for m in re.finditer(r"\.AppendLine\(\s*\)|Environment\.NewLine", stripped):
            found += 1
            line = stripped[: m.start()].count("\n") + 1
            token = m.group(0)
            fail(f"{rel}:{line}: {token} is platform-dependent; use an explicit '\\n' "
                 f"in a Core transform whose output is compared or stored")

    if not found:
        ok("no platform-dependent newlines in Core transforms")


def check_editor_commit_trigger():
    """
    [14] Common editor text fields commit per keystroke, not on LostFocus.

    The question editor template is rebuilt when the selected question changes.
    A field bound with UpdateSourceTrigger=LostFocus loses its last edit if the
    user types then clicks another question before focus leaves the box -- the
    template tears down first and the pending value is never written back. This
    bit Hint, and then Explanation (b60). Both must commit on PropertyChanged.

    Scoped to the shared Hint/Explanation bindings in the common fields template,
    which every question type reuses -- those are the fields a user edits and
    then switches away from. (Numeric/essay fields that parse on commit may keep
    LostFocus deliberately; they are not checked here.)
    """
    print("\n[14] Editor fields commit per keystroke")

    rel = "QuizBuilder.App/Views/Questions/QuestionEditorTemplates.xaml"
    path = os.path.join(ROOT, rel)
    if not os.path.exists(path):
        fail(f"{rel}: not found")
        return

    code = open(path, encoding="utf-8").read()
    checked = 0
    local_fail = False
    for field in ("Hint", "Explanation"):
        m = re.search(r"\{Binding\s+" + field + r"\b[^}]*\}", code)
        if not m:
            fail(f"{rel}: no binding found for {field}")
            local_fail = True
            continue
        checked += 1
        if "LostFocus" in m.group(0):
            fail(f"{rel}: {field} binds UpdateSourceTrigger=LostFocus; use "
                 f"PropertyChanged or the last edit is lost when switching questions")
            local_fail = True

    if checked and not local_fail:
        ok(f"{checked} common editor field(s) commit on PropertyChanged")


def check_maui_xaml_namespace():
    """
    [16] Player (MAUI) XAML uses the 2009 x: namespace, not WPF's 2006.

    MAUI XAML must declare xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml".
    A file that declares the WPF 2006 namespace instead breaks x:DataType / x:String
    resolution and fails the MAUI XAML compile -- invisible here (no MAUI build), so
    it only shows up in CI's android/ios jobs. b71's StreaksPage shipped with 2006
    and broke both. Flag any Player .xaml that declares winfx/2006/xaml.
    """
    print("\n[16] MAUI XAML x: namespace (2009, not WPF 2006)")

    bad = 0
    for f in sorted(glob.glob(os.path.join(ROOT, "QuizBuilder.Player/**/*.xaml"), recursive=True)):
        rel = os.path.relpath(f, ROOT)
        code = open(f, encoding="utf-8").read()
        if "winfx/2006/xaml" in code:
            bad += 1
            fail(f"{rel}: declares the WPF x: namespace (winfx/2006/xaml); MAUI needs "
                 f"winfx/2009/xaml or x:DataType/x:String won't compile in CI")

    if bad == 0:
        ok("Player XAML uses the MAUI x: namespace")


def check_self_notify():
    """
    [17] No self-referential [NotifyPropertyChangedFor] in Player (MVVM Toolkit).

    `[NotifyPropertyChangedFor(nameof(Foo))]` on the field `_foo` (which generates
    property `Foo`) is MVVMTK0015 -- the target must be a DIFFERENT property. The
    generated property already raises its own notification. This is a source-
    generator error, invisible without a MAUI build, so it only fails in CI's
    android/ios jobs (b71's AnalyticsViewModel hit it). Flag the self-reference.
    """
    print("\n[17] No self-referential NotifyPropertyChangedFor (Player)")

    bad = 0
    for f in sorted(glob.glob(os.path.join(ROOT, "QuizBuilder.Player/**/*.cs"), recursive=True)):
        rel = os.path.relpath(f, ROOT)
        lines = open(f, encoding="utf-8").read().splitlines()
        for i, ln in enumerate(lines):
            m = re.search(r"NotifyPropertyChangedFor\(nameof\((\w+)\)\)", ln)
            if not m:
                continue
            target = m.group(1)
            for j in range(i + 1, min(i + 4, len(lines))):
                fm = re.search(r"private\s+[\w<>\?\[\].,\s]+?\s+_(\w+)\s*[=;]", lines[j])
                if fm:
                    prop = fm.group(1)[0].upper() + fm.group(1)[1:]
                    if prop == target:
                        bad += 1
                        fail(f"{rel}:{j + 1}: [NotifyPropertyChangedFor(nameof({target}))] on the "
                             f"field that generates {target} is MVVMTK0015 (must target a DIFFERENT "
                             f"property); remove it.")
                    break

    if bad == 0:
        ok("no self-referential NotifyPropertyChangedFor")


def check_static_command_refresh():
    """
    [15] RelayCommand.RaiseCanExecuteChanged is called statically, not on an
    instance.

    This project's RelayCommand.RaiseCanExecuteChanged() is a STATIC method
    (it calls CommandManager.InvalidateRequerySuggested, refreshing all commands).
    Calling it through a command instance -- `SomeCommand.RaiseCanExecuteChanged()`
    -- is a C# compile error (CS0176) that only surfaces in CI, since there's no
    .NET SDK locally. b70 shipped exactly that and cost a CI round-trip. Catch it
    here: flag any `<ident>Command.RaiseCanExecuteChanged(` that isn't the static
    `RelayCommand.` form.
    """
    print("\n[15] Static RelayCommand.RaiseCanExecuteChanged")

    bad = 0
    for f in sorted(glob.glob(os.path.join(ROOT, "QuizBuilder.App/**/*.cs"), recursive=True)):
        rel = os.path.relpath(f, ROOT)
        code = re.sub(r"//.*", "", open(f, encoding="utf-8").read())
        for m in re.finditer(r"(\w+)\.RaiseCanExecuteChanged\s*\(", code):
            if m.group(1) != "RelayCommand":
                bad += 1
                fail(f"{rel}: '{m.group(0)}' calls a STATIC method on an instance; "
                     f"use RelayCommand.RaiseCanExecuteChanged() (CS0176 in CI otherwise)")

    if bad == 0:
        ok("no instance-style RaiseCanExecuteChanged calls")


def check_shared_sitting_navigation():
    """
    [18] Resume index and back-nav gate go through Core's SittingNavigation.

    The resume-start-index and back-navigation rules are shared by the desktop
    all-at-once take and the mobile pager. They live once in
    QuizBuilder.Core/Services/SittingNavigation.cs and are proven in
    tools/port/resume_nav_port.py + SittingNavigationTests. If a take surface
    re-rolls the "first unanswered" loop locally instead of calling the helper,
    the two can silently drift (the exact class of bug this project keeps
    hitting on cross-surface features). Require both VMs that resume a sitting
    to reference SittingNavigation, and require the helper + its test to exist.
    """
    print("\n[18] Shared SittingNavigation on both take surfaces")

    helper = os.path.join(ROOT, "QuizBuilder.Core/Services/SittingNavigation.cs")
    test = os.path.join(ROOT, "QuizBuilder.Tests/SittingNavigationTests.cs")

    if not os.path.exists(helper):
        fail("QuizBuilder.Core/Services/SittingNavigation.cs is missing")
        return
    if not os.path.exists(test):
        fail("QuizBuilder.Tests/SittingNavigationTests.cs is missing")

    helper_src = open(helper, encoding="utf-8").read()
    for name in ("ResumeIndex", "BackNavigationEnabled"):
        if name not in helper_src:
            fail(f"SittingNavigation.cs is missing {name}")

    surfaces = {
        "QuizBuilder.App/ViewModels/TakeQuizViewModel.cs": "SittingNavigation",
        "QuizBuilder.Player/ViewModels/TakeViewModel.cs": "SittingNavigation",
    }
    for rel, needle in surfaces.items():
        path = os.path.join(ROOT, rel)
        if not os.path.exists(path):
            fail(f"{rel} is missing")
            continue
        if needle not in open(path, encoding="utf-8").read():
            fail(f"{rel} resumes a sitting without calling Core {needle} "
                 f"(resume-index logic must not be re-rolled per surface)")

    if not failures:
        ok("both take surfaces route resume/nav through SittingNavigation")


def check_bank_tagging():
    """
    [19] Question-bank tags/difficulty go through Core's BankTagging, and the
    legacy Category is migrated (never read for filtering).

    The bank gained multi-tags + difficulty in b78, replacing the single
    free-text Category. The migration and filter rules live once in
    QuizBuilder.Core/Services/BankTagging.cs (proven in bank_tags_port.py,
    tested in BankTaggingTests). Guard that the helper exists, the service
    uses it, and nothing still filters on the retired Category field.
    """
    print("\n[19] Question-bank tagging via Core BankTagging")

    helper = os.path.join(ROOT, "QuizBuilder.Core/Services/BankTagging.cs")
    if not os.path.exists(helper):
        fail("QuizBuilder.Core/Services/BankTagging.cs is missing")
        return

    helper_src = open(helper, encoding="utf-8").read()
    for name in ("NormaliseTags", "Migrate", "MatchesFilter", "DistinctTags"):
        if name not in helper_src:
            fail(f"BankTagging.cs is missing {name}")

    svc = os.path.join(ROOT, "QuizBuilder.Core/Services/QuestionBankService.cs")
    if os.path.exists(svc):
        svc_src = open(svc, encoding="utf-8").read()
        if "BankTagging" not in svc_src:
            fail("QuestionBankService does not route through BankTagging")
        if "BankTagging.Migrate" not in svc_src:
            fail("QuestionBankService.Load does not migrate legacy Category via BankTagging.Migrate")

    # The bank VM must not filter on the retired Category field.
    vm = os.path.join(ROOT, "QuizBuilder.App/ViewModels/QuestionBankViewModel.cs")
    if os.path.exists(vm):
        vm_src = open(vm, encoding="utf-8").read()
        if ".Category" in vm_src or ".Categories()" in vm_src or ".SetCategory(" in vm_src:
            fail("QuestionBankViewModel still references the retired Category API")

    if not failures:
        ok("bank tags/difficulty routed through BankTagging; Category migrated")


def check_bank_images():
    """
    [20] Question-bank images use the sidecar + GC helper, and pulling an entry
    into a quiz bridges the bank sidecar to the .qbx package.

    b79 gives bank entries images stored in a sidecar folder
    (question-bank-images/), content-addressed like the package, with orphan GC
    via Core BankImageGc (proven in bank_image_gc_port.py). A bank entry has no
    package, so on pull the bytes must be copied into the quiz package via
    AddImage and the question repointed. Guard the helper, the service wiring,
    and the pull bridge so a refactor can't quietly sever them.
    """
    print("\n[20] Question-bank images: sidecar + GC + package bridge")

    helper = os.path.join(ROOT, "QuizBuilder.Core/Services/BankImageGc.cs")
    if not os.path.exists(helper):
        fail("QuizBuilder.Core/Services/BankImageGc.cs is missing")
        return
    helper_src = open(helper, encoding="utf-8").read()
    for name in ("ReferencedFiles", "Orphans"):
        if name not in helper_src:
            fail(f"BankImageGc.cs is missing {name}")

    svc = os.path.join(ROOT, "QuizBuilder.Core/Services/QuestionBankService.cs")
    if os.path.exists(svc):
        s = open(svc, encoding="utf-8").read()
        if "BankImageGc" not in s:
            fail("QuestionBankService does not use BankImageGc for orphan cleanup")
        if "question-bank-images" not in s:
            fail("QuestionBankService is missing the sidecar image directory name")
        for m in ("SetImage", "ClearImage", "GetImage"):
            if m not in s:
                fail(f"QuestionBankService is missing {m}")

    vm = os.path.join(ROOT, "QuizBuilder.App/ViewModels/QuestionBankViewModel.cs")
    if os.path.exists(vm):
        v = open(vm, encoding="utf-8").read()
        # The pull must copy bank image bytes into the quiz package.
        if "_package.AddImage" not in v:
            fail("QuestionBankViewModel does not copy a pulled entry's image into "
                 "the quiz package (_package.AddImage missing)")

    if not failures:
        ok("bank images sidecar + GC wired; pull bridges to the package")


def check_answer_key_export():
    """
    [21] The standalone answer-key export is wired end to end.

    b80 adds an "Answer key" output to Publish: a compact instructor sheet
    rendered by the shared HtmlExporter (AnswerKeyOnly mode) so its numbering
    and wording match the quiz. Guard the option, the exporter branch, the VM
    method, and the view button+handler so a refactor can't orphan one end.
    """
    print("\n[21] Answer-key export wired (option → exporter → VM → view)")

    opts = os.path.join(ROOT, "QuizBuilder.Core/Interfaces/IHtmlExporter.cs")
    if os.path.exists(opts) and "AnswerKeyOnly" not in open(opts, encoding="utf-8").read():
        fail("HtmlExportOptions is missing AnswerKeyOnly")

    exp = os.path.join(ROOT, "QuizBuilder.Core/Services/HtmlExporter.cs")
    if os.path.exists(exp) and "AnswerKeyOnly" not in open(exp, encoding="utf-8").read():
        fail("HtmlExporter does not branch on AnswerKeyOnly")

    vm = os.path.join(ROOT, "QuizBuilder.App/ViewModels/PublishViewModel.cs")
    if os.path.exists(vm) and "ExportAnswerKeyAsync" not in open(vm, encoding="utf-8").read():
        fail("PublishViewModel is missing ExportAnswerKeyAsync")

    view = os.path.join(ROOT, "QuizBuilder.App/Views/PublishView.xaml.cs")
    if os.path.exists(view) and "ExportAnswerKeyAsync" not in open(view, encoding="utf-8").read():
        fail("PublishView code-behind does not call ExportAnswerKeyAsync")

    xaml = os.path.join(ROOT, "QuizBuilder.App/Views/PublishView.xaml")
    if os.path.exists(xaml) and "OnExportAnswerKeyClick" not in open(xaml, encoding="utf-8").read():
        fail("PublishView.xaml has no Answer key button wired to OnExportAnswerKeyClick")

    if not failures:
        ok("answer-key export wired from option through to the Publish button")


def check_atomic_store_writes():
    """
    [22] Every JSON data store persists through AtomicFile, never a bare
    File.WriteAllText over its live file.

    A direct write truncates the target the instant it opens; a crash or pulled
    drive mid-write then leaves a half-file that Load reads as empty — silently
    wiping the store (bank, history, settings, review progress, streaks, paused
    attempts, player library). AtomicFile writes a temp then swaps, and keeps a
    recoverable .bak. Guard that no store file writes its own persistence path
    directly. (b55 added AtomicFile; b82 finished migrating the stragglers.)
    """
    print("\n[22] JSON stores write atomically (no bare File.WriteAllText on a store path)")

    stores = [
        "QuizBuilder.Core/Services/QuestionBankService.cs",
        "QuizBuilder.Core/Services/AttemptHistoryService.cs",
        "QuizBuilder.Core/Services/PausedAttemptService.cs",
        "QuizBuilder.Core/Services/ReviewProgressStore.cs",
        "QuizBuilder.Core/Services/StudyActivityStore.cs",
        "QuizBuilder.Core/Services/SettingsService.cs",
        "QuizBuilder.Player/Services/QuizLibraryService.cs",
    ]

    # A bare write to the store's own path, by its common variable names.
    offenders = re.compile(r"File\.WriteAllText\(\s*(_path|_settingsPath|IndexPath)\b")

    for rel in stores:
        path = os.path.join(ROOT, rel)
        if not os.path.exists(path):
            fail(f"{rel} is missing")
            continue
        src = open(path, encoding="utf-8").read()
        if offenders.search(src):
            fail(f"{rel} writes its store path with a bare File.WriteAllText "
                 f"(use AtomicFile.Write — a torn write wipes the store)")
        if "AtomicFile" not in src:
            fail(f"{rel} never references AtomicFile (should persist through it)")

    if not failures:
        ok("all JSON stores persist through AtomicFile")


def check_study_mode_answer_lock():
    """
    [23] In study mode, an answer is locked once checked (both apps).

    After "Check answer" shows Correct/Not-quite, the answer must not change, or
    the verdict (and the final grade, which re-reads the answer) would
    contradict what's on screen. Both take surfaces expose CanEdit (=!checked)
    and the input controls bind IsEnabled to it. Guard that the gate exists so a
    later edit can't quietly reintroduce the drift.
    """
    print("\n[23] Study-mode answer lock after Check (desktop + player)")

    desktop = os.path.join(ROOT, "QuizBuilder.App/ViewModels/TakeQuizViewModel.cs")
    player = os.path.join(ROOT, "QuizBuilder.Player/ViewModels/QuestionPresenters.cs")

    for rel, path in (("TakeQuizViewModel", desktop), ("QuestionPresenters", player)):
        if not os.path.exists(path):
            fail(f"{rel} is missing")
            continue
        src = open(path, encoding="utf-8").read()
        if "CanEdit" not in src:
            fail(f"{rel} has no CanEdit gate (study-mode answers wouldn't lock after Check)")
        if "!CanEdit" not in src and "!_parent.CanEdit" not in src and "!_canEdit()" not in src:
            fail(f"{rel} never guards a mutation on CanEdit (lock not enforced)")

    # The views should disable the answer widgets too (visible half of the lock).
    for rel in ("QuizBuilder.App/Views/TakeQuizWindow.xaml",
                "QuizBuilder.Player/Views/TakePage.xaml"):
        path = os.path.join(ROOT, rel)
        if os.path.exists(path) and "CanEdit" not in open(path, encoding="utf-8").read():
            fail(f"{rel} does not bind IsEnabled to CanEdit")

    if not failures:
        ok("both apps lock the answer after Check in study mode")


def check_take_window_virtualized():
    """
    [24] The desktop take window virtualizes its question list.

    A 400+ question sitting must not realize every question's visual tree at
    once. The host must be a ListBox (owns its scroll + virtualizes), carry the
    virtualization settings, and resume-scroll must use ScrollIntoView — the old
    ItemsControl + ContainerFromIndex approach doesn't virtualize and its scroll
    returns null for off-screen rows. Guard against a regression to ItemsControl.
    """
    print("\n[24] Desktop take window virtualizes the question list")

    xaml = os.path.join(ROOT, "QuizBuilder.App/Views/TakeQuizWindow.xaml")
    if os.path.exists(xaml):
        s = open(xaml, encoding="utf-8").read()
        if 'ListBox x:Name="QuestionsHost"' not in s:
            fail("QuestionsHost is not a ListBox (needed to virtualize the paper)")
        if "VirtualizingStackPanel.IsVirtualizing" not in s or "CanContentScroll" not in s:
            fail("QuestionsHost is missing virtualization settings")

    cs = os.path.join(ROOT, "QuizBuilder.App/Views/TakeQuizWindow.xaml.cs")
    if os.path.exists(cs):
        c = open(cs, encoding="utf-8").read()
        if "ScrollIntoView" not in c:
            fail("resume-scroll must use ListBox.ScrollIntoView (works under virtualization)")
        if "ContainerFromIndex" in c:
            fail("resume-scroll still uses ContainerFromIndex (returns null for "
                 "virtualized off-screen rows)")

    if not failures:
        ok("take window uses a virtualizing ListBox with ScrollIntoView resume")


def check_review_where_label():
    """
    [25] The spell and grammar dialogs show the item number (WhereLabel).

    A finding should read "Q3 · Choice" / "Card 2 · ..." so the author knows the
    exact question/card, not just the section. Both review VMs must surface
    TextField.WhereLabel (which folds in ItemNumber) rather than the bare Label.
    """
    print("\n[25] Review dialogs show the question/card number (WhereLabel)")

    inv = os.path.join(ROOT, "QuizBuilder.Core/Services/DocumentTextInventory.cs")
    if os.path.exists(inv):
        s = open(inv, encoding="utf-8").read()
        if "WhereLabel" not in s or "ItemNumber" not in s:
            fail("DocumentTextInventory is missing ItemNumber/WhereLabel")

    for rel in ("QuizBuilder.App/ViewModels/SpellCheckViewModel.cs",
                "QuizBuilder.App/ViewModels/GrammarCheckViewModel.cs"):
        path = os.path.join(ROOT, rel)
        if os.path.exists(path) and "WhereLabel" not in open(path, encoding="utf-8").read():
            fail(f"{rel} shows Field.Label instead of Field.WhereLabel (no item number)")

    if not failures:
        ok("both review dialogs surface the item number via WhereLabel")


def check_grammar_providers():
    """
    [26] GrammarBot + custom providers wired end to end.

    b87 adds AiProvider.GrammarBot (own adapter, matches[]->GrammarSuggestion via
    Core GrammarBotMapper) and AiProvider.Custom (OpenAI-style remote endpoint +
    bearer key). Guard: the enum has both, the mapper + GrammarBot provider
    exist, the dispatcher routes all four, and DI constructs them — so a refactor
    can't half-wire a provider (selectable in Settings but dead at call time).
    """
    print("\n[26] GrammarBot + custom grammar providers wired")

    enum = os.path.join(ROOT, "QuizBuilder.Core/Interfaces/ISettingsService.cs")
    if os.path.exists(enum):
        s = open(enum, encoding="utf-8").read()
        for v in ("GrammarBot", "Custom", "CustomEndpointUrl"):
            if v not in s:
                fail(f"AiProvider/AiReviewSettings is missing {v}")

    if not os.path.exists(os.path.join(ROOT, "QuizBuilder.Core/Services/GrammarBotMapper.cs")):
        fail("GrammarBotMapper.cs is missing")
    if not os.path.exists(os.path.join(ROOT, "QuizBuilder.App/Services/GrammarBotReviewProvider.cs")):
        fail("GrammarBotReviewProvider.cs is missing")

    disp = os.path.join(ROOT, "QuizBuilder.App/Services/DispatchingGrammarProvider.cs")
    if os.path.exists(disp):
        d = open(disp, encoding="utf-8").read()
        if "AiProvider.GrammarBot" not in d or "AiProvider.Custom" not in d:
            fail("DispatchingGrammarProvider does not route GrammarBot/Custom")

    di = os.path.join(ROOT, "QuizBuilder.App/App.xaml.cs")
    if os.path.exists(di):
        a = open(di, encoding="utf-8").read()
        if "GrammarBotReviewProvider" not in a:
            fail("App DI never constructs GrammarBotReviewProvider")

    if not failures:
        ok("GrammarBot + custom providers reach the dispatcher and DI")


def check_dictionary_packs():
    """
    [27] Add-on dictionary packs wired end to end.

    b88 lets the offline spell-checker layer domain word-lists (Legal, Math, …)
    over the Hunspell base via CompositeSpellDictionary + WordListPackParser
    (Core, tested) and DictionaryPackStore (App discovery/IO). Guard: the Core
    pieces exist, the offline provider composes packs, DI constructs the store,
    the bundled .txt packs are embedded in the csproj, and the pack files exist.
    """
    print("\n[27] Add-on dictionary packs wired")

    for rel in ("QuizBuilder.Core/Services/CompositeSpellDictionary.cs",
                "QuizBuilder.Core/Services/WordListPackParser.cs",
                "QuizBuilder.Core/Services/WordListPack.cs",
                "QuizBuilder.App/Services/DictionaryPackStore.cs"):
        if not os.path.exists(os.path.join(ROOT, rel)):
            fail(f"{rel} is missing")

    prov = os.path.join(ROOT, "QuizBuilder.App/Services/OfflineSpellProvider.cs")
    if os.path.exists(prov) and "CompositeSpellDictionary" not in open(prov, encoding="utf-8").read():
        fail("OfflineSpellProvider does not compose dictionary packs")

    di = os.path.join(ROOT, "QuizBuilder.App/App.xaml.cs")
    if os.path.exists(di) and "DictionaryPackStore" not in open(di, encoding="utf-8").read():
        fail("App DI never registers DictionaryPackStore")

    csproj = os.path.join(ROOT, "QuizBuilder.App/QuizBuilder.App.csproj")
    if os.path.exists(csproj) and "Dictionaries\\Packs" not in open(csproj, encoding="utf-8").read():
        fail("csproj does not embed the dictionary pack .txt files")

    packdir = os.path.join(ROOT, "QuizBuilder.App/Resources/Dictionaries/Packs")
    if not os.path.isdir(packdir) or not any(f.endswith(".txt") for f in os.listdir(packdir)):
        fail("no bundled dictionary pack .txt files found")

    if not failures:
        ok("dictionary packs: Core + store + provider + DI + embedded packs present")


def main():
    print("=" * 60)
    print("  Quiz Builder pre-build validation")
    print("=" * 60)

    check_xml()
    check_batch()
    check_xaml_classes()
    check_pack_uris()
    check_resource_keys()
    check_static_resource_keys()
    check_attached_properties()
    check_markup_extensions()
    check_call_signatures()
    check_itemssource_types()
    check_collating_assertions()
    check_datacontext_shadowing()
    check_deterministic_newlines()
    check_editor_commit_trigger()
    check_static_command_refresh()
    check_maui_xaml_namespace()
    check_self_notify()
    check_shared_sitting_navigation()
    check_bank_tagging()
    check_bank_images()
    check_answer_key_export()
    check_atomic_store_writes()
    check_study_mode_answer_lock()
    check_take_window_virtualized()
    check_review_where_label()
    check_grammar_providers()
    check_dictionary_packs()

    print("\n" + "=" * 60)
    if failures:
        print(f"  {len(failures)} FAILURE(S)")
        for f in failures:
            print(f"    - {f}")
        print("=" * 60)
        return 1
    print("  ALL CHECKS PASSED")
    print("=" * 60)
    return 0


if __name__ == "__main__":
    sys.exit(main())
