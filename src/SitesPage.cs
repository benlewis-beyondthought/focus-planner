using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FocusPlanner
{
    /// <summary>The sites that the user calls a waste of time.</summary>
    public class SitesPage : IslandPage
    {
        readonly Engine e;
        readonly StackPanel list = new StackPanel();
        readonly TextBox box;
        readonly Tap add;
        string key;

        public SitesPage(Engine e)
        {
            this.e = e;
            box = U.Named(new TextBox { Tag = "Add a site, such as x.com", MaxLength = 120, FontFamily = U.Sans }, "Site");
            add = U.Mid(U.Pill("Add", true, Add));
            box.TextChanged += delegate { add.IsEnabled = SiteWatch.Host(box.Text) != null; };
            box.KeyDown += delegate(object s, KeyEventArgs k) { if (k.Key == Key.Enter) { k.Handled = true; Add(); } };
            add.IsEnabled = false;
            Root = U.Col(0, U.Text("Time wasted", 14, 20, C.Text, 600), U.Wrap(U.Text("Focus counts the time you spend on these sites. It never saves which pages you open.", 13, 20, C.Muted)), U.At(list, 0, 12, 0, 0), U.At(U.Cols("*a", box, U.At(add, 8, 0, 0, 0)), 0, 12, 0, 4));
            Refresh();
        }

        public override bool Draft { get { return box.Text != ""; } }
        public override void Shown() { if (!App.Aside) box.Focus(); }

        public override void Refresh()
        {
            var today = Planner.WastedOn(e.D, Clock.Today);
            string k = string.Join("|", e.D.sites.Select(s => s + Minutes(today, s)));
            if (k == key) return;
            key = k;
            list.Children.Clear();
            foreach (string s in e.D.sites)
            {
                string site = s;
                var row = U.Cols("*aa", U.Mid(U.Ellipsis(U.Text(site, 13, 20, C.Text, 500))), U.Mid(U.At(U.Text(Minutes(today, site), 12, 16, C.Muted), 12, 0, 6, 0)), U.Mid(U.Named(U.IconButton(U.IconCross, "Remove", C.Clear, C.Fill, 24, delegate { e.SetSites(e.D.sites.Where(x => x != site)); }), "Remove " + site)));
                row.Height = 32;
                list.Children.Add(row);
            }
        }

        static string Minutes(Dictionary<string, double> today, string site) { return today.ContainsKey(site) && today[site] >= 1 ? Fmt.Dur(Math.Floor(today[site])) + " today" : ""; }

        void Add()
        {
            string site = SiteWatch.Host(box.Text);
            if (site == null) return;
            box.Text = "";
            e.SetSites(e.D.sites.Concat(new[] { site }));
            Refresh();
            box.Focus();
        }
    }
}
