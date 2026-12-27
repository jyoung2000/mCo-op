using System.IO;

namespace MCoop;

public partial class MainWindow
{
    private async void LaunchGuest(Profile source, FriendEntry host, Activity activity, Guid account)
    {
        if (launching || installing || scanning != null || activity.Hash != activity.Ready) return;
        installing = true;
        Busy(true);
        CloseFriends();
        try
        {
            Message("Checking downloaded mods for " + host.Name + "…");
            var root = IntegratedPrism.Default.Library;
            string created = await Task.Run(() => GuestInstance.Create(source,activity,root,CancellationToken.None));
            added.Add(created);
            installing = false;
            await Refresh();
            var plan = result.Plans.Single(p => ContainsPath(created,p.Profile.Folder));
            if (!IsLoaded || !plan.CanLaunch || plan.State != State.Installed)
                throw new IOException("Check the new instance before playing.");
            await LaunchProfile(new Row(plan,null),null);
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            while (IsLoaded && !limit.IsCancellationRequested)
            {
                await Task.Delay(3000,limit.Token);
                var connection = LocalFriends.Find(plan.Profile);
                if (connection == null) continue;
                var data = await connection.List(limit.Token);
                if (data.Account != account) throw new IOException("Account changed. Join from Friends.");
                var current = data.Activity?.FirstOrDefault(a => a.Id == host.Id && a.State == "coop");
                if (!data.Ready || current == null || current.Hash.Length == 0) continue;
                if (current.Hash != activity.Hash || current.Session != activity.Session)
                    throw new IOException("Host session changed. Join from Friends.");
                var response = await connection.Action(account,host,"join",activity.Session,limit.Token);
                Message(response.Message);
                return;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message(ex is IOException ? ex.Message : "Could not finish joining. Check your instance and open Friends.");
        }
        finally { installing = false; Busy(false); }
    }
}
