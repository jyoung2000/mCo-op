using System.Text.Json;

namespace MCoop;

public sealed record CatalogPage(Pack[] Items,string[] Pending,string[] Failed);

public sealed partial class PackCatalog
{
    public const string AllSources="All sources";

    private readonly SemaphoreSlim compatibilityRequests=new(5);

    public async Task SearchAcross(string term,Action<CatalogPage> publish,CancellationToken ct,
        Profile? profile=null,ContentKind kind=ContentKind.Mod,Profile[]? loaders=null,
        string[]? includedSources=null,Func<Pack,CancellationToken,Task<bool>>? compatible=null)
    {
        ct.ThrowIfCancellationRequested();
        term=term.Trim();
        if(profile==null && LooksLikeLink(term))
        {
            publish(new([await ResolveLink(term,ct)],[],[]));
            return;
        }
        string[] sources=profile==null?[MR,Curse,Ftb,Technic]:kind==ContentKind.Mod?[MR,Curse]:[MR];
        if(includedSources!=null) sources=sources.Where(includedSources.Contains).ToArray();
        if(sources.Length==0) { publish(new([],[],[])); return; }
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        var token=deadline.Token;
        var query=Uri.EscapeDataString(term);
        // The FTB search index returns both FTB and CurseForge project IDs.
        var index=profile==null && query!="" && sources.Contains(Ftb) && sources.Contains(Curse) ? Json($"{FtbUrl}/search/20?term={query}",token) : null;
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
        async Task<bool> Accept(Pack item)
        {
            try
            {
                await compatibilityRequests.WaitAsync(token);
                try { return await compatible!(item,token); }
                finally { compatibilityRequests.Release(); }
            }
            catch(Exception ex) when (ex is HttpRequestException or IOException or JsonException or
                InvalidOperationException or KeyNotFoundException or FormatException or OperationCanceledException)
            {
                return false;
            }
        }
        async Task<List<Pack>?> Filter(Pack[] batch)
        {
            var valid=await Task.WhenAll(batch.Select(Accept));
            return batch.Where((_,i)=>valid[i]).ToList();
        }
        var pending=sources.ToDictionary(x=>x,Fetch);
        var remaining=new Dictionary<string,Queue<Pack[]>>();
        var matches=new Dictionary<string,List<Pack>>();
        var failures=new List<string>();
        while(pending.Count>0)
        {
            await Task.WhenAny(pending.Values);
            ct.ThrowIfCancellationRequested();
            foreach(var (source,task) in pending.Where(pair=>pair.Value.IsCompleted).ToArray())
            {
                pending.Remove(source);
                var items=await task;
                if(items==null) { failures.Add(source); continue; }
                if(compatible==null) { matches[source]=items; continue; }
                if(!remaining.TryGetValue(source,out var batches))
                {
                    // Check a few candidates per provider at a time so early matches can be shown immediately.
                    remaining[source]=batches=new(items.DistinctBy(p=>p.Id).Chunk(4));
                    matches[source]=[];
                }
                else matches[source].AddRange(items);
                if(token.IsCancellationRequested) failures.Add(source);
                else if(batches.TryDequeue(out var batch)) pending[source]=Filter(batch);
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
