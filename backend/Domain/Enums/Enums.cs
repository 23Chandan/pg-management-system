namespace PgManagement.Api.Domain.Enums;

public enum UserRole
{
    SuperAdmin,
    PgOwner,
    PgManager,
    Guest
}

public enum BedStatus
{
    Vacant,
    Reserved,
    Occupied,
    Maintenance
}

public enum UnitType
{
    Room,
    Hall
}

public enum AmenityCategory
{
    Utilities,
    Services,
    ParkingAndSafety,
    Other
}

public enum InvoiceStatus
{
    Unpaid,
    Partial,
    Paid,
    Overdue
}

public enum AdvancePaymentStatus
{
    Pending,
    Paid,
    Refunded,
    Forfeited
}

public enum BookingStatus
{
    Pending,
    Confirmed,
    CheckedIn,
    Cancelled
}

public enum PaymentMode
{
    Cash,
    Upi,
    BankTransfer,
    Card,
    Razorpay,
    Cashfree,
    DepositAdjusted
}

public enum CommunicationType
{
    RentReminder,
    PaymentReceipt,
    Welcome,
    Notice,
    BirthdayWish,
    FestivalBroadcast,
    General,
    Test
}

public enum CommunicationChannel
{
    Sms,
    WhatsApp,
    Email,
    InApp
}

public enum CommunicationStatus
{
    Queued,
    Sent,
    Delivered,
    Read,
    Failed
}

public enum StaffRole
{
    Caretaker,
    Warden,
    Cook,
    Cleaner,
    Security,
    Maintenance,
    Other
}

public enum OnboardingPaymentType
{
    AdvanceBooking,
    Registration
}

public enum OnboardingPaymentMode
{
    Online,
    Cash
}

public enum OnboardingPaymentStatus
{
    Pending,
    Paid
}

public enum ExpenseCategory
{
    Electricity,
    Food,
    Maintenance,
    Salary,
    Other
}

public enum ComplaintStatus
{
    Open,
    InProgress,
    Resolved
}

public enum GuestStayStatus
{
    Active,
    PendingVerification,
    CheckedOut,
    Rejected
}

public enum PaymentApprovalStatus
{
    Approved,
    PendingApproval,
    Rejected
}

public enum InitialPaymentOption
{
    RentAndDeposit,
    RentOnly
}

public enum GuestOnboardingStatus
{
    LinkSent,
    Opened,
    DetailsSubmitted,
    Paid,
    Active,
    Expired,
    Cancelled
}

public enum OnboardingManualPaymentMode
{
    NotPaid,
    Cash,
    Upi,
    BankTransfer
}
