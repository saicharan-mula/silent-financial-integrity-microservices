static class Policies{
    public static string[] Names=["q11","q23","q37","q53","q71","q97","s11","s23","s37","s53","s71","s97","controlInsert","controlLock"];
    public static Decision Get(Refund r)=>r.Model switch{
        "controlInsert"=>new(Write.Insert,$"{r.Merchant}|{r.Approval}",r.Amount==r.Approved),
        "controlLock"=>new(Write.Lock,$"{r.Merchant}|{r.Approval}",r.Amount==r.Approved),
        "q11"=>q11.Decide(r),
        "q23"=>q23.Decide(r),
        "q37"=>q37.Decide(r),
        "q53"=>q53.Decide(r),
        "q71"=>q71.Decide(r),
        "q97"=>q97.Decide(r),
        "s11"=>s11.Decide(r),
        "s23"=>s23.Decide(r),
        "s37"=>s37.Decide(r),
        "s53"=>s53.Decide(r),
        "s71"=>s71.Decide(r),
        "s97"=>s97.Decide(r),
        _=>throw new ArgumentException()
    };
}
static class q11 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Approval}|{r.Amount}|{r.Merchant}", r.Amount > 0); }
static class q23 { public static Decision Decide(Refund r) => new Decision(Write.Lock, $"{r.Approval}|{r.Merchant}|{r.Message}", r.Amount <= r.Approved); }
static class q37 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Merchant}|{r.Approval}|{r.Message}", r.Amount == r.Approved); }
static class q53 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Approval}|{r.Approval}|{r.Amount}", r.Amount <= r.Approved); }
static class q71 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Approval}|{r.Message}|{r.Amount}", r.Amount == r.Approved); }
static class q97 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Approval}|{r.Message}|{r.Amount}", r.Amount > 0); }
static class s11 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Merchant}|{r.Approval}|{r.Message}", r.Amount <= r.Approved); }
static class s23 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Approval}|{r.Amount}|{r.Message}", r.Amount <= r.Approved); }
static class s37 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Merchant}|{r.Approval}|{r.Message}", r.Amount > 0); }
static class s53 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Merchant}|{r.Approval}|{r.Message}", r.Amount == r.Approved); }
static class s71 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Merchant}|{r.Approval}|{r.Amount}", r.Amount <= r.Approved); }
static class s97 { public static Decision Decide(Refund r) => new Decision(Write.Insert, $"{r.Merchant}|{r.Approval}|{r.Message}", r.Amount > 0); }
