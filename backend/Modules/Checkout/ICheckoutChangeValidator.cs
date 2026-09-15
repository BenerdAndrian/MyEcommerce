public interface ICheckoutChangeValidator
{
    void Validate(CheckoutChange change);
    void Validate(IEnumerable<CheckoutChange> changes);
}