using Xpos.Application.Security;
using Xpos.UI.Models;

namespace Xpos.Application.Hardware;

public enum HardwareJobState { Submitting, Submitted, NeedsReview, Reviewed }
public sealed record HardwareJob(Guid Id, string Kind, string Reference, string Printer, string Operator, int Copies, DateTimeOffset At, HardwareJobState State, DateTimeOffset? UpdatedAt = null, string? ReviewBy = null, string? ReviewNote = null);

// This is a submission journal, not proof of physical output. Never replay an ambiguous job.
internal static class HardwareJobs
{
    internal const string Section = "hardware-jobs-v1";
    private static HardwareJob[] From(PosDocument d) => d.Get(Section, () => Array.Empty<HardwareJob>());
    private static Permission Required(string kind) => kind switch
    {
        "Sale receipt" or "Sale drawer" => Permission.Checkout,
        "Receipt copy" or "Return receipt" => Permission.SalesHistory,
        "Labels" => Permission.Products,
        "Test receipt" or "Test label" or "Test drawer" => Permission.Settings,
        _ => throw new InvalidOperationException("Unknown hardware job type.")
    };
    internal static HardwareJob? Begin(string kind, string reference, string printer, int copies = 1)
    {
        OperationAccess.Require(Required(kind));
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 160 || string.IsNullOrWhiteSpace(printer) || printer.Length > 1024 || copies is <1 or >10000)
            throw new InvalidOperationException("Invalid hardware job details.");
        var actor = LocalPosStore.CurrentOperator;
        return LocalPosStore.Update<HardwareJob?>(d => {
            var rows = From(d);
            // A completed sale may request its automatic drawer pulse once, even after uncertain submission.
            if (kind == "Sale drawer")
            {
                if (rows.Any(j => j.Kind == kind && j.Reference == reference)) return null;
                if (!DrawerTestConfirmed(d,printer)) throw new InvalidOperationException("Physically confirm a successful drawer test for this printer before automatic opening.");
            }
            var job = new HardwareJob(Guid.NewGuid(), kind, reference, printer, actor, copies, DateTimeOffset.UtcNow, HardwareJobState.Submitting);
            d.Set(Section, rows.Append(job).ToArray()); return job;
        });
    }
    internal static void Finish(Guid id, bool submitted)
    {
        LocalPosStore.Update(d => {
            var rows = From(d); var job = rows.Single(j => j.Id == id);
            OperationAccess.Require(Required(job.Kind)); OperationAccess.RequireActor(job.Operator);
            if (job.State != HardwareJobState.Submitting) throw new InvalidOperationException("Hardware job already finalized.");
            d.Set(Section, rows.Select(j => j.Id == id ? j with { State = submitted ? HardwareJobState.Submitted : HardwareJobState.NeedsReview, UpdatedAt = DateTimeOffset.UtcNow } : j).ToArray()); return true;
        });
    }
    internal static bool DrawerTestConfirmed(PosDocument d,string printer) => From(d).Any(j=>j.Kind=="Test drawer" && j.State==HardwareJobState.Submitted && j.ReviewBy!=null && string.Equals(j.Printer,printer,StringComparison.OrdinalIgnoreCase));
    internal static void ConfirmDrawerTest(Guid id)
    {
        OperationAccess.Require(Permission.Settings);
        LocalPosStore.Update(d=> {
            var rows=From(d);var job=rows.Single(j=>j.Id==id);
            if(job.Kind!="Test drawer" || job.State!=HardwareJobState.Submitted || job.ReviewBy!=null) throw new InvalidOperationException("Only a submitted, unconfirmed drawer test may be confirmed.");
            d.Set(Section,rows.Select(j=>j.Id==id?j with{ReviewBy=LocalPosStore.CurrentOperator,ReviewNote="Physical drawer opening confirmed by operator",UpdatedAt=DateTimeOffset.UtcNow}:j).ToArray());return true;
        });
    }
    // Called once while the process owns the local database instance lock, before UI login.
    internal static void RecoverInterrupted()
    {
        if(!LocalPosStore.ReadDocument(d=>From(d).Any(j=>j.State==HardwareJobState.Submitting)))return;
        LocalPosStore.Update(d=>{var rows=From(d); d.Set(Section,rows.Select(j=>j.State==HardwareJobState.Submitting?j with{State=HardwareJobState.NeedsReview,UpdatedAt=DateTimeOffset.UtcNow}:j).ToArray());return true;});
    }
    internal static HardwareJob[] Read() { OperationAccess.Require(Permission.Settings); return LocalPosStore.ReadDocument(From); }
    internal static void Review(Guid id, string note)
    {
        OperationAccess.Require(Permission.Settings); note = note.Trim();
        if (note.Length is <1 or >300) throw new InvalidOperationException("Enter a review note (1–300 characters).");
        LocalPosStore.Update(d => {
            var rows = From(d); var job = rows.Single(j => j.Id == id);
            if (job.State != HardwareJobState.NeedsReview) throw new InvalidOperationException("Only uncertain jobs require review.");
            d.Set(Section, rows.Select(j => j.Id == id ? j with { State = HardwareJobState.Reviewed, ReviewBy = LocalPosStore.CurrentOperator, ReviewNote = note, UpdatedAt = DateTimeOffset.UtcNow } : j).ToArray()); return true;
        });
    }
}
