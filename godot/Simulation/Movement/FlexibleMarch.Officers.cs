namespace Quiberon.Simulation;

// Values also identify the uniform in the live frame. Company posts are
// independent of the persistent commander assigned to the whole battalion.
public enum CompanyPost : byte
{
    Private, Captain, Drummer, Lieutenant, RearSergeant, CentreSergeant, LeftSergeant,
    FactionEnsign, BattalionEnsign, ColourSergeant, LieutenantColonel, Adjutant, Major, Fifer, Bugler
}

internal sealed partial class FlexibleMarch
{
    private readonly CompanyPost[]? posts;

    // Key by original identity, never the compacted survivor index. Use
    // distributed rear-rank identities so proportional losses don't always
    // take the captain (or the whole staff) first.
    private static CompanyPost[] AssignPosts(int strength, CompanyPost musician, int companies = CompanyCount)
    {
        var result = new CompanyPost[strength];
        for (int c=0; c<companies; c++)
        {
            int start = (strength*c + companies-1)/companies;
            int end = (strength*(c+1) + companies-1)/companies;
            int size = end-start;
            if (size<6) continue;
            int front = Math.Max(2,(size-4+1)/2);
            result[start+Math.Min(front-2,(front+1)/2)] = CompanyPost.CentreSergeant;
            result[start+front-1] = CompanyPost.LeftSergeant;
            int staff = size-front;
            result[start+front+staff/8] = CompanyPost.Lieutenant;
            result[start+front+3*staff/8] = musician;
            result[start+front+5*staff/8] = CompanyPost.Captain;
            result[start+front+7*staff/8] = CompanyPost.RearSergeant;
            if (companies == 1 || size < 9) continue;

            // Keep each pair of colours with its own inner company.
            int available = start;
            void Assign(CompanyPost post)
            {
                while (result[available] != CompanyPost.Private) available++;
                result[available++] = post;
            }
            if (c is 1 or 2)
            {
                Assign(c == 1 ? CompanyPost.FactionEnsign : CompanyPost.BattalionEnsign);
                Assign(CompanyPost.ColourSergeant);
                Assign(c == 1 ? CompanyPost.LieutenantColonel : CompanyPost.Adjutant);
            }
            else Assign(CompanyPost.Major);
        }
        return result;
    }

    private CompanyPost Post(int index) =>
        posts?[soldiers == null ? index : soldiers[index].Identity] ?? CompanyPost.Private;

    private void DressLine(int company, int[] members, Vec2[] slots, Vec2 centre, Vec2 forward, Vec2 side)
    {
        // Reserve one file for each standard and its guard. The mounted
        // officer takes a rear file and steps back alongside company staff.
        int lineCount = 0, horse = -1, guard = -1, ensign = -1, left = -1, middle = -1;
        foreach (int i in members)
        {
            switch (Post(i))
            {
                case CompanyPost.LeftSergeant: left = i; break;
                case CompanyPost.CentreSergeant: middle = i; break;
                case CompanyPost.FactionEnsign:
                case CompanyPost.BattalionEnsign: ensign = i; break;
                case CompanyPost.ColourSergeant: guard = i; break;
                case CompanyPost.Major:
                case CompanyPost.LieutenantColonel:
                case CompanyPost.Adjutant: horse = i; break;
                case CompanyPost.Private: break;
                default: continue;
            }
            lineCount++;
        }
        bool atLeft = company is 0 or 2;
        int frontPosts = (left >= 0 ? 1 : 0) + (middle >= 0 ? 1 : 0) + (ensign >= 0 ? 1 : 0);
        int rearPosts = (guard >= 0 ? 1 : 0) + (horse >= 0 ? 1 : 0);
        int files = Math.Max((lineCount+1)/2, Math.Max(frontPosts,rearPosts));
        int flagFile = atLeft ? 0 : files-1;
        int leftFile = ensign >= 0 && atLeft ? 1 : 0;
        int last = files-1 - (ensign >= 0 && !atLeft ? 1 : 0);
        int middleFile = Math.Clamp((files+1)/2,0,Math.Max(0,last));
        if (left >= 0 && middleFile == leftFile) middleFile++;
        int horseFile = flagFile;
        if (company is 1 or 2 && files > 1) horseFile += atLeft ? 1 : -1;

        int oldFiles = (members.Length+1)/2;
        double pitch = FileSpacing*Math.Min(1.1,(oldFiles-1.0)/Math.Max(1,files-1));
        double staffPitch = Math.Max(1,files*pitch/4);
        int next = 0;
        var sum = Vec2.Zero;
        foreach (int i in members)
        {
            double staff = Post(i) switch
            {
                CompanyPost.Lieutenant => -1.5,
                CompanyPost.Drummer or CompanyPost.Fifer or CompanyPost.Bugler => -.5,
                CompanyPost.Captain => .5,
                CompanyPost.RearSergeant => 1.5,
                _ => 0
            };
            Vec2 offset;
            if (staff != 0)
                offset = side*(staff*staffPitch) - forward*(3*RankSpacing);
            else
            {
                int place;
                if (i == left) place = leftFile;
                else if (i == middle) place = middleFile;
                else if (i == ensign) place = flagFile;
                else if (i == guard) place = files+flagFile;
                else if (i == horse) place = files+horseFile;
                else
                {
                    while ((left >= 0 && next == leftFile) || (middle >= 0 && next == middleFile) ||
                           (ensign >= 0 && next == flagFile) || (guard >= 0 && next == files+flagFile) ||
                           (horse >= 0 && next == files+horseFile)) next++;
                    place = next++;
                }
                double depth = i == horse ? -3 : place >= files ? -.5 : .5;
                offset = side*((place%files-(files-1)*.5)*pitch) + forward*(depth*RankSpacing);
            }
            slots[i] = offset;
            sum += offset;
        }
        var shift = centre-sum/members.Length;
        foreach (int i in members) slots[i] += shift;
    }
}
