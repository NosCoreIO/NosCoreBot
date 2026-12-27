using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using ConsoleTableExt;
using Discord;
using Humanizer;

namespace NosCoreBot.Modules
{
    public static class Leaderboard
    {
        public static int Size => 24;

        public static Embed Build(IReadOnlyCollection<(int Rank, User User)> users)
        {
            var builder = new EmbedBuilder()
                .WithTitle("Point Leaderboard")
                .WithColor(Color.Red)
                .WithFooter("Note: The points on the leaderboard don't have the same value.\nContribution:x10 --- Donation:x5 --- Packets:x5 (past translation points still count x1)");
            if (users.Count == 0)
            {
                return builder.WithDescription("Nobody has points yet.").Build();
            }

            var table = new DataTable();
            table.Columns.Add("Rank  ", typeof(string));
            table.Columns.Add("Username ", typeof(string));
            table.Columns.Add("Donation    ", typeof(int));
            table.Columns.Add("Packets     ", typeof(int));
            table.Columns.Add("Contribution", typeof(int));
            foreach (var (rank, user) in users)
            {
                var medal = rank switch
                {
                    1 => "🥇",
                    2 => "🥈",
                    3 => "🥉",
                    _ => "\u2728"
                };
                table.Rows.Add(medal + rank.Ordinalize(new CultureInfo("en")), $"**{user.Username}**",
                    user.Get(PointType.DonationPoint), user.Get(PointType.PacketPoint), user.Get(PointType.ContributionPoint));
            }

            var lines = ConsoleTableBuilder.From(table)
                .WithFormat(ConsoleTableBuilderFormat.Minimal)
                .TrimColumn()
                .Export().ToString().ReplaceLineEndings("\n").Split('\n');
            var title = lines[0].Replace(" ", "\u2007\u2007");
            var content = new StringBuilder();
            foreach (var line in lines.Skip(2).Where(l => l.Length > 0).Select(l => l.Replace(' ', '\u2000')))
            {
                if (content.Length + 1 + line.Length > EmbedFieldBuilder.MaxFieldValueLength)
                {
                    builder.AddField(title, content.ToString());
                    content.Clear();
                    title = "---";
                }

                content.Append(content.Length == 0 ? "" : "\n").Append(line);
            }

            return builder.AddField(title, content.ToString()).Build();
        }
    }
}
