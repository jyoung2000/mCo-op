using System.Text.Json;

namespace MCoop;

public sealed record CatalogPage(Pack[] Items,string[] Pending,string[] Failed);

public sealed partial class PackCatalog
{
    public const string AllSources="All sources";

    public async Task SearchAcross(string term,Action<CatalogPage> publish,CancellationToken ct,
        Profile? profile=null,ContentKind kind=ContentKind.Mod,Profile[]? loaders=null)
    {
        ct.ThrowIfCancellationRequested();
        term=term.Trim();
        if(profile==null && LooksLikeLink(term))
        {
            publish(new([await ResolveLink(term,ct)],[],[]));
            return;
        }
        string[] sources=profile==null?[MR,Curse,Ftb,Technic]:kind==ContentKind.Mod?[MR,Curse]:[MR];
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        var token=deadline.Token;
        var query=Uri.EscapeDataString(term);
        // The FTB search index returns both FTB and CurseForge project IDs.
        var index=profile==null && query!="" ? Json($"{FtbUrl}/search/20?term={query}",token) : null;
        async Task<List<Pack>?> Fetch(string source)
        {
            try
            {
                if(profile!=null) return await SearchContent(profile,kind,source,term,token,loaders);
                if(index!=null && source==Curse) return await SearchCurse(query,token,await index);
                if(index!=null && source==Ftb) return await FtbResults(await index,token);
                return await Search(source,term,token);
            }
            catch(Exception ex) when (ex is HttpRequestException or IOException or JsonException or
                InvalidOperationException or KeyNotFoundException or FormatException or OperationCanceledException)
            {
                return null;
            }
        }
        var pending=sources.ToDictionary(x=>x,Fetch);
        var matches=new Dictionary<string,List<Pack>>();
        var failures=new List<string>();
        while(pending.Count>0)
        {
            await Task.WhenAny(pending.Values);
            ct.ThrowIfCancellationRequested();
            foreach(var (source,task) in pending.Where(pair=>pair.Value.IsCompleted).ToArray())
            {
                pending.Remove(source);
                if(await task is {} items) matches[source]=items;
                else failures.Add(source);
            }
            // Interleave provider ranks. Providers use different download metrics.
            int Rank(string title)=>term==""?0:title.Equals(term,StringComparison.OrdinalIgnoreCase)?0:
                title.StartsWith(term,StringComparison.OrdinalIgnoreCase)?1:title.Contains(term,StringComparison.OrdinalIgnoreCase)?2:3;
            var rows=sources.Where(matches.ContainsKey)
                .SelectMany(source=>matches[source].DistinctBy(x=>x.Id).Select((pack,i)=>(pack,i)))
                .OrderBy(x=>Rank(x.pack.Name)).ThenBy(x=>x.i).Select(x=>x.pack).ToArray();
            publish(new(rows,pending.Keys.ToArray(),failures.ToArray()));
        }
    }
}
