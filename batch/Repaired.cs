static class Repaired {
public static List<Refund> Apply(List<Refund> input)
{

    var acceptedRefunds = new HashSet<(string Merchant, string Approval, string Message)>();

    foreach (var refund in input)
    {
        if (refund.Amount == refund.Approved)
        {
            if (!acceptedRefunds.Contains((refund.Merchant, refund.Approval, refund.Message)))
            {
                acceptedRefunds.Add((refund.Merchant, refund.Approval, refund.Message));
            }
        }
    }

    return input.Where(r => acceptedRefunds.Contains((r.Merchant, r.Approval, r.Message))).ToList();
}


}
