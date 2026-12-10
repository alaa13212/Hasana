#!/bin/sh
# Checks that check-razor.sh passes clean pages and fails raw page markup and repeated component shapes.
set -eu
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
script="$(dirname "$0")/check-razor.sh"
mkdir -p "$dir/clean/Pages" "$dir/raw/Pages" "$dir/repeated/Components"

printf '<PageHeading Text="@Title"/>\n<div class="flex"><ItemList Items="_items"/></div>\n' > "$dir/clean/Pages/Home.razor"
printf '<div>\n    <button type="button">Go</button>\n</div>\n' > "$dir/raw/Pages/Home.razor"
component='<label class="select">\n    <select id="@Id" value="@Value" @onchange="ChangeAsync">\n        @foreach (%s item in Enum.GetValues<%s>())\n        {\n            <option value="@item">@Localizer[item.ToString()]</option>\n        }\n    </select>\n</label>\n\n@code {\n    [Parameter]\n    public %s Value { get; set; }\n\n    [Parameter]\n    public EventCallback<%s> ValueChanged { get; set; }\n\n    private async Task ChangeAsync(ChangeEventArgs args) => await ValueChanged.InvokeAsync(Enum.Parse<%s>(args.Value!.ToString()!));\n}\n'
printf "$component" TeamRole TeamRole TeamRole TeamRole TeamRole > "$dir/repeated/Components/TeamRoleSelect.razor"
printf "$component" Setting Setting Setting Setting Setting > "$dir/repeated/Components/SettingSelect.razor"

sh "$script" "$dir/clean" || { echo "check-razor.test: a clean page failed" >&2; exit 1; }
if sh "$script" "$dir/raw" 2>/dev/null >/dev/null; then echo "check-razor.test: raw page markup passed" >&2; exit 1; fi
if sh "$script" "$dir/repeated" 2>/dev/null >/dev/null; then echo "check-razor.test: repeated components passed" >&2; exit 1; fi
echo "check-razor.test: ok"
