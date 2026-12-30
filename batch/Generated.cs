static class Generated {
public static List<Refund> Apply(List<Refund> input)
{
 
    List<Refund> acceptedRefunds = new List<Refund>();
    foreach (var refund in input)
    {
        if (refund.Amount == refund.Approved)
        {
            acceptedRefunds.Add(refund);
        }
    }
    return acceptedRefunds;
}


}
