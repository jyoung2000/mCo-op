using System.Collections.ObjectModel;
using System.Windows.Controls;

namespace MCoop;

internal sealed class SearchResults(ListBox listing, TextBlock summary, PackCatalog catalog,
    SemaphoreSlim artwork,CancellationToken token)
{
    private readonly ObservableCollection<CatalogResult> rows=[];
    private readonly Dictionary<(string,string),CatalogResult> existing=new();

    internal void Show(CatalogPage page)
    {
        if(token.IsCancellationRequested) return;
        listing.ItemsSource=rows;
        int position=0;
        foreach(var pack in page.Items)
        {
            var key=(pack.Source,pack.Id);
            if(!existing.TryGetValue(key,out var row))
            {
                existing.Add(key,row=new CatalogResult(pack));
                rows.Insert(position,row);
                _=row.LoadArt(catalog,artwork,token);
            }
            position++;
        }
        var labels=new[]{PackCatalog.MR,PackCatalog.Curse,PackCatalog.Ftb,PackCatalog.Technic}
            .Select(source=>(source,count:page.Items.Count(p=>p.Source==source))).Where(x=>x.count>0)
            .Select(x=>$"{x.source} {x.count}").ToList();
        if(page.Pending.Length>0) labels.Add("Searching "+string.Join(", ",page.Pending)+"…");
        if(page.Failed.Length>0) labels.Add("Unavailable  "+string.Join(", ",page.Failed));
        summary.Text=string.Join("   •   ",labels);
        summary.ToolTip=summary.Text;
        if(rows.Count>0 && (listing.SelectedIndex<0 ||
            System.Windows.Input.Keyboard.FocusedElement is TextBox { Name:"Term" or "Query" }))
            listing.SelectedIndex=0;
    }
}
