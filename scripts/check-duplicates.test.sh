#!/bin/sh
# Self-check for check-duplicates.sh. Run: sh scripts/check-duplicates.test.sh
set -eu
dir=$(dirname "$0")
work=$(mktemp -d)
trap 'rm -rf "$work" "$work.config.json" "$work.out"' EXIT

# A method of 10 lines with enough in it to count.
method() {
  printf '    public int %s(int start)\n    {\n' "$1"
  printf '        int total = start * 2 + 1;\n        total += Enumerable.Range(0, start).Sum(step => step * 3);\n'
  printf '        if (total > 100)\n            total -= start / 4;\n'
  printf '        string label = $"{total} of {start}";\n        Console.WriteLine(label.Trim().ToUpperInvariant());\n'
  printf '        return total + label.Length;\n    }\n'
}

# expect pass|fail extension first-file second-file description: checks a fresh folder holding the two files.
expect() {
  rm -rf "$work"/*
  printf '%s\n' "$3" > "$work/First.$2"
  printf '%s\n' "$4" > "$work/Second.$2"
  if sh "$dir/check-duplicates.sh" "$work" >/dev/null 2>&1; then actual=pass; else actual=fail; fi
  [ "$actual" = "$1" ] || { echo "FAIL: $5 should $1" >&2; exit 1; }
}

copy="namespace Sample;

public sealed class Counter
{
$(method Count)
}"
other="namespace Sample;

public sealed class Other
{
$(method Tally)
}"
renamed_lines="namespace Sample;

public sealed class Short
{
    public int Count(int start) => start * 2;
}"
expect fail cs "$copy" "$(printf '%s' "$copy" | sed 's/Counter/Copier/')" "a method copied into a second C# file"
expect fail cs "namespace Sample;

public sealed class Twice
{
$(method One)

$(method Two)
}" "$renamed_lines" "a method copied within one C# file"
expect pass cs "$copy" "$renamed_lines" "C# files with nothing in common"

# Two short handlers of 11 lines and under 40 tokens, as a Razor component's code block might hold.
handlers="namespace Sample;

public sealed class Section
{
    private async Task SavedAsync()
    {
        _forms.Saved();
        await OnChanged.InvokeAsync();
    }

    private async Task AddedAsync()
    {
        _forms.Added();
        await OnChanged.InvokeAsync();
    }
}"
expect fail cs "$handlers" "$(printf '%s' "$handlers" | sed 's/Section/Other/')" "two short handlers copied into a second C# file"

usings=""
for name in Alpha Beta Gamma Delta Epsilon Zeta Eta Theta Iota Kappa Lambda Mu; do usings="${usings}using Sample.$name;
"; done
expect pass cs "${usings}
namespace Sample;

public sealed class First;" "${usings}
namespace Sample;

public sealed class Second;" "the same twelve using directives in two files"

markup='<div class="flex flex-col gap-2">
    <h2 class="text-lg font-semibold">@Title</h2>
    <p class="text-muted">@Summary</p>
    <ul class="list">
        @foreach (string item in Items)
        {
            <li class="list-row"><span class="truncate">@item</span><button class="btn btn-ghost btn-sm" @onclick="() => Remove(item)">@Label</button></li>
        }
    </ul>
    <button class="btn btn-primary" @onclick="AddAsync">@AddText</button>
</div>'
expect fail razor "$markup" "$markup" "Razor markup copied into a second component"
expect pass razor "$markup" '<p>@Title</p>' "Razor components with nothing in common"
broken="$work.config.json"
printf '{ "minLines": ' > "$broken"
status=0
CHECK_DUPLICATES_CONFIG="$broken" sh "$dir/check-duplicates.sh" "$work" >"$work.out" 2>&1 || status=$?
rm -f "$broken"
[ "$status" = 2 ] && grep -q 'jscpd failed' "$work.out" || { echo "FAIL: a config jscpd cannot read should report a tool failure, not copies" >&2; cat "$work.out" >&2; exit 1; }
rm -f "$work.out"
echo "check-duplicates: all checks pass"
