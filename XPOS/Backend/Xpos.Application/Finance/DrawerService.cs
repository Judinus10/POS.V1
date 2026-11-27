using Xpos.Application.Checkout;
using Xpos.Application.Security;
using Xpos.Application.Settings;
using Xpos.UI.Models;

namespace Xpos.Application.Finance;

public sealed record DrawerSession(Guid Id, DateTime Day, DateTimeOffset OpenedAt, string OpenedBy, decimal Opening)
{
    public DateTimeOffset? ClosedAt { get; init; }
    public string? ClosedBy { get; init; }
    public decimal? Counted { get; init; }
    public decimal? ExpectedAtClose { get; init; }
    public string? DifferenceReason { get; init; }
    public long Revision { get; init; }
}
public sealed record DrawerMovement(Guid Id, Guid? SessionId, DateTimeOffset At, string Kind, decimal Amount, string Description, string Operator);
public sealed record DrawerState(DrawerSession[] Sessions, DrawerMovement[] Movements)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public DrawerSession? Active => Sessions.SingleOrDefault(s => s.ClosedAt == null);
    public DrawerSession? ForDay(DateTime day) => Sessions.SingleOrDefault(s => s.Day == day.Date);
    public DrawerTotals Totals(DrawerSession session)
    {
        var rows = Movements.Where(m => m.SessionId == session.Id).ToArray();
        return new(session.Opening, rows.Where(m=>m.Kind=="Sales").Sum(m=>m.Amount), rows.Where(m=>m.Kind=="Cash In").Sum(m=>m.Amount), -rows.Where(m=>m.Kind is "Cash Out" or "Expense").Sum(m=>m.Amount), -rows.Where(m=>m.Kind=="Cash Refund").Sum(m=>m.Amount));
    }
}
public sealed record DrawerTotals(decimal Opening, decimal Sales, decimal In, decimal Out, decimal Refunds)
{
    public decimal Expected => Opening + Sales + In - Out - Refunds;
}

// One logical local drawer. All changes share the POS store transaction with sales/refunds.
internal static class DrawerService
{
    internal const string Section = "cash-drawer-v1";
    internal static DrawerState From(PosDocument d) => d.Get(Section, () => new DrawerState([], []));
    internal static DrawerState Read() => LocalPosStore.ReadDocument(From);
    private static DateTimeOffset Now(PosDocument d) => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SettingsService.From(d).Zone());
    internal static DrawerSession Open(decimal opening) {
        OperationAccess.Require(Permission.Finance);
        if (!PaymentRules.IsMoney(opening)) throw new InvalidOperationException("Enter a valid opening float.");
        return LocalPosStore.Update(d=>{
            var state=From(d); var now=Now(d);
            if(state.Active!=null) throw new InvalidOperationException("Close the active drawer first.");
            if(state.ForDay(now.Date)!=null) throw new InvalidOperationException("A drawer session already exists for this business date.");
            var session=new DrawerSession(Guid.NewGuid(), now.Date, now, LocalPosStore.CurrentOperator, opening);
            d.Set(Section,state with{Sessions=[..state.Sessions,session]}); return session;
        });
    }
    internal static void RecordCash(PosDocument d, Guid operation, string kind, decimal amount, string description) {
        if(amount==0) return;
        if(kind is not ("Sales" or "Cash Refund") || !PaymentRules.IsMoney(amount)) throw new InvalidOperationException("Invalid cash transaction.");
        var state=From(d); var session=state.Active;
        if(session==null && SettingsService.From(d).Enabled("active_drawer",false)) throw new InvalidOperationException("An authorized operator must open the cash drawer before recording cash sales or refunds.");
        Append(d,state,session,operation,kind,kind=="Cash Refund"?-amount:amount,description);
    }
    internal static void Movement(Guid sessionId, Guid operation, string kind, decimal amount, string description) {
        OperationAccess.Require(Permission.Finance);
        if(kind is not ("Cash In" or "Cash Out" or "Expense") || !PaymentRules.IsMoney(amount) || amount<=0) throw new InvalidOperationException("Enter a valid positive movement amount.");
        LocalPosStore.Update(d=>{
            var state=From(d); var session=state.Active;
            if(session==null || session.Id!=sessionId) throw new InvalidOperationException("The selected drawer is no longer open.");
            Append(d,state,session,operation,kind,kind=="Cash In"?amount:-amount,description); return true;
        });
    }
    private static void Append(PosDocument d, DrawerState state, DrawerSession? session, Guid id, string kind, decimal amount, string description) {
        var actor=LocalPosStore.CurrentOperator; description=description.Trim();
        if(id==Guid.Empty || description.Length is <1 or >500) throw new InvalidOperationException("Enter a description up to 500 characters and a valid operation ID.");
        var existing=state.Movements.SingleOrDefault(m=>m.Id==id);
        if(existing!=null) {
            if(existing.SessionId==session?.Id && existing.Kind==kind && existing.Amount==amount && existing.Description==description && existing.Operator==actor) return;
            throw new InvalidOperationException("Cash movement identifier already used.");
        }
        if(session!=null && amount<0 && state.Totals(session).Expected+amount<0) throw new InvalidOperationException("Insufficient expected cash in the open drawer. Record a cash-in or correct the discrepancy before paying out.");
        var row=new DrawerMovement(id,session?.Id,Now(d),kind,amount,description,actor);
        d.Set(Section,state with{Movements=[..state.Movements,row],Sessions=state.Sessions.Select(s=>s.Id==session?.Id?s with{Revision=checked(s.Revision+1)}:s).ToArray()});
    }
    internal static DrawerSession Close(Guid id,long revision,decimal counted,string reason) {
        OperationAccess.Require(Permission.Finance);
        if(!PaymentRules.IsMoney(counted) || reason.Trim().Length>500) throw new InvalidOperationException("Enter valid counted cash and a reason up to 500 characters.");
        return LocalPosStore.Update(d=>{
            var state=From(d); var session=state.Active;
            if(session==null || session.Id!=id || session.Revision!=revision) throw new InvalidOperationException("Drawer activity changed. Refresh and count the cash again.");
            var expected=state.Totals(session).Expected;var prefs=SettingsService.From(d);
            if(prefs.Enabled("difference_reason",true) && Math.Abs(counted-expected)>prefs.Number("cash_tolerance",0) && string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Enter a reason for the cash difference.");
            var closed=session with{ClosedAt=Now(d),ClosedBy=LocalPosStore.CurrentOperator,Counted=counted,ExpectedAtClose=expected,DifferenceReason=reason.Trim(),Revision=checked(session.Revision+1)};
            d.Set(Section,state with{Sessions=state.Sessions.Select(s=>s.Id==id?closed:s).ToArray()});return closed;
        });
    }
}
