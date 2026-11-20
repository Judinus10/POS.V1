namespace Xpos.UI.Views;
internal enum OfferProgressState { Upcoming, Current, Completed }
internal static class OfferProgressPolicy
{
    internal static OfferFormSection[] Sections(bool advanced,bool retainedRules) => advanced||retainedRules
        ? [OfferFormSection.Details,OfferFormSection.Products,OfferFormSection.Schedule,OfferFormSection.Rules]
        : [OfferFormSection.Details,OfferFormSection.Products,OfferFormSection.Schedule];
    internal static bool Complete(OfferFormSection section,IEnumerable<string> errors) => !errors.Any(key=>OfferFormPolicy.SectionFor(key)==section);
    internal static OfferProgressState State(OfferFormSection section,OfferFormSection current,IEnumerable<string> errors) => section==current
        ? OfferProgressState.Current : Complete(section,errors)?OfferProgressState.Completed:OfferProgressState.Upcoming;
    internal static bool Dirty(string? baseline,string current,bool saved) => !saved&&baseline!=null&&!StringComparer.Ordinal.Equals(baseline,current);
}
