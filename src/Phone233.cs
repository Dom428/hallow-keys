// Hallow Keys 2.33 - folder colours and icons, and the order of your own fields, from the phone (with Hallow Keys for Android 1.22+). PhoneLevel 6.
// 2.28 keeps each folder's look in the vault (FolderStyles: name, colour, icon, T = UTC ticks, Dev; merged folder by folder, the latest wins) and
// the phone has shown them since Android 1.11, but a phone could not set them: 2.32 refuses any change it doesn't know ("Unknown change") and
// keeps the PC's own field order whatever order a phone sends. 2.33 takes both through the outbox like every other phone change:
//   folder look  {"op":"folderstyle","id":"000...0" (32 zeros - it is about no item),"base":"","name":<phone>,"type":"",
//                 "item":{"name":<the folder>,"color":"#RRGGBB" | null,"icon":<one of FolderStyles.IconChoices> | null}}
//                both null (or "") = the look taken off. Nothing else is taken. Applied with the list's own merge rule (FolderStyles.Merge) at the
//                record's time, so the vault ends up as the phone showed it and a later change on a PC beats an older phone change.
//   field order  "order": [<field id>...] on an "edit" (never an add) - your own fields in the order the phone shows them. Applied after
//                "fields" (so a field added in the same edit can be placed too): the listed fields of yours take the places your listed fields
//                had, in the listed order; ids that aren't fields of yours on the item (unknown, or a kind's own field) are ignored; a field of
//                yours not listed keeps its place. The kind's own fields stay first, as ItemTypes.Ordered shows them.
// Everything is checked first and refused with a reason otherwise. The PCs' line in the vault (Pcs[].Phone) says 6, so phones know they may
// send these; 2.32 and older refuse them ("Unknown change" / Unknown field "order") and apply nothing, and older phones never send them.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowKeys
{
    public static class Phone233
    {
        public const string FolderOp = "folderstyle", NoItem = "00000000000000000000000000000000";
        public const int MaxFolder = 200, MaxOrder = 200, MaxFieldId = 64;
        static readonly string[] FolderKeys = { "name", "color", "icon" };
        static readonly Regex Hex6 = new Regex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant);

        static string Text(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) ? o as string : null; }
        static bool NullOrText(Dictionary<string, object> m, string k) { object o; return !m.TryGetValue(k, out o) || o == null || o is string; }

        // ---- folder look (null = fine)
        public static string CheckFolder(PhoneChanges.Record r)
        {
            const string only = "A folder look carries only name, color and icon.";
            if (r.Id != NoItem) return "A folder look names no item.";
            if (r.Base.Length > 0) return "A folder look has no version.";
            var it = r.Item;
            if (it == null || it.Count == 0) return only;
            foreach (var k in it.Keys) if (!FolderKeys.Contains(k)) return only;
            var name = Text(it, "name");
            if (name == null || name.Length == 0) return "A folder look names no folder.";
            if (name.Length > MaxFolder || name.Trim() != name || name.Any(c => c < 32)) return "The folder's name isn't valid.";
            if (!NullOrText(it, "color") || !NullOrText(it, "icon")) return only;
            var color = Text(it, "color") ?? ""; var icon = Text(it, "icon") ?? "";
            if (color.Length > 0 && !Hex6.IsMatch(color)) return "\"" + (color.Length > 20 ? color.Substring(0, 20) + "..." : color) + "\" isn't a colour (#RRGGBB).";
            if (icon.Length > 0 && !FolderStyles.IconChoices.Contains(icon)) return "\"" + (icon.Length > 40 ? icon.Substring(0, 40) + "..." : icon) + "\" isn't one of the folder icons.";
            return null;
        }
        // a checked phone change: merged into the vault's list (the latest wins); the log line, or null when the vault already had something newer
        public static string ApplyFolder(VaultData d, PhoneChanges.Record r)
        {
            var name = Text(r.Item, "name"); var color = Text(r.Item, "color"); var icon = Text(r.Item, "icon");
            color = string.IsNullOrEmpty(color) ? null : color.ToUpperInvariant(); icon = string.IsNullOrEmpty(icon) ? null : icon;
            var before = d.FolderStyles == null ? null : d.FolderStyles.FirstOrDefault(x => x.Name == name);
            var was = before == null ? null : before.Clone();
            if (was == null && color == null && icon == null) return null;   // nothing to take off
            FolderStyles.Merge(d, new VaultData { FolderStyles = new List<FolderStyle> { new FolderStyle { Name = name, Color = color, Icon = icon, T = r.When.Ticks, Dev = r.Dev } } });
            var now = d.FolderStyles.First(x => x.Name == name);
            if (was != null && was.Color == now.Color && was.Icon == now.Icon && was.T == now.T) return null;
            if (now.Color == null && now.Icon == null) return "from " + r.Name + ": folder \"" + name + "\" back to the plain look";
            return "from " + r.Name + ": folder \"" + name + "\" now " + Describe(now.Color, now.Icon);
        }
        static string Describe(string color, string icon)
        {
            var c = color == null ? null : FolderStyles.Palette.FirstOrDefault(p => string.Equals(p[1], color, StringComparison.OrdinalIgnoreCase));
            var cs = color == null ? "" : c != null ? c[0].ToLowerInvariant() : color;
            if (icon == null) return cs;
            return (cs.Length > 0 ? cs + ", " : "") + "icon " + icon;
        }

        // ---- field order (null = fine); [cur] the item the edit is for
        public static string CheckOrder(object o, string op)
        {
            if (op != "edit") return "Only an edit can put the fields in another order.";
            var l = o as ArrayList; if (l == null || l.Count > MaxOrder) return "The field order is damaged.";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var x in l)
            {
                var s = x as string;
                if (s == null || s.Length == 0 || s.Length > MaxFieldId || s.Any(c => c < 33 || c > 126)) return "The field order is damaged.";
                if (!seen.Add(s)) return "The field order names a field twice.";
            }
            return null;
        }
        // the listed fields of yours take the places your listed fields had, in the listed order; the rest stay where they are
        public static void ApplyOrder(Item p, IEnumerable<string> order)
        {
            var mine = new Dictionary<string, CustomField>(StringComparer.Ordinal);
            foreach (var f in p.Fields) if (!ItemTypes.IsBuiltIn(p, f) && !ItemTypes.IsSeed(p, f) && !mine.ContainsKey(f.Id)) mine[f.Id] = f;
            var listed = order.Where(id => mine.ContainsKey(id)).Distinct(StringComparer.Ordinal).Select(id => mine[id]).ToList();
            if (listed.Count < 2) return;
            var set = new HashSet<CustomField>(listed);
            var slots = new List<int>(); for (int i = 0; i < p.Fields.Count; i++) if (set.Contains(p.Fields[i])) slots.Add(i);
            for (int i = 0; i < slots.Count; i++) p.Fields[slots[i]] = listed[i];
        }
    }
}
