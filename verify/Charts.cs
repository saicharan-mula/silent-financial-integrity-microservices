using System.Text;
static class Charts
{
    public static void Render(Trial[] trials, string output)
    {
        Directory.CreateDirectory(output);
        void Bars(string file, string title, string[] labels, string[] series, int[][] values, int max)
        {
            var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='920' height='344'><rect width='920' height='344' fill='white'/>");
            void Text(int x,int y,string text,int size=18) =>
                svg.Append($"<text x='{x}' y='{y}' font-family='sans-serif' font-size='{size}' fill='#162c44'>{text}</text>");
            Text(16,28,title,23);
            string[] palette = ["#006d77","#bd5229","#435b9a"];
            for(int i=0;i<labels.Length;i++)
            {
                Text(16,89+i*83,labels[i]);
                for(int j=0;j<series.Length;j++)
                {
                    int n=values[i][j], width=n*625/max, y=52+i*83+j*21;
                    svg.Append($"<rect x='217' y='{y}' width='{width}' height='16' fill='{palette[j]}'/>");
                    Text(226+width,y+14,n.ToString(),16);
                }
            }
            for(int j=0;j<series.Length;j++)
            {
                svg.Append($"<rect x='{90+j*260}' y='312' width='18' height='15' fill='{palette[j]}'/>");
                Text(115+j*260,326,series[j]);
            }
            File.WriteAllText(Path.Combine(output,file),svg.Append("</svg>").ToString());
        }
        var race = new[]{"repeat","distinct","mixed"}.Select(m =>
            new[]{"none","amount","operation"}.Select(p => trials.Count(t =>
                t.Stage=="race" && t.Schedule==m && t.Policy==p && t.Wrong)).ToArray()).ToArray();
        Bars("fig5.svg","Incorrect ledgers per 15 batches",["One ID repeated","All IDs distinct","Mixed requests"],
            ["No key","Amount key","Operation key"],race,15);
        var checks = new[]{"capture","refund","race"}.Select(s => new[]{
            trials.Count(t=>t.Stage==s && t.Wrong && t.Simple),
            trials.Count(t=>t.Stage==s && t.Wrong && t.Audit)}).ToArray();
        Bars("fig6.svg","Incorrect outcomes detected",["Payments (40)","Refunds (56)","Concurrent (60)"],
            ["Single check","SQL reconciliation"],checks,60);
    }
}
