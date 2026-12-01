// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Showcase.Corpus;

/// <summary>A field of a demo domain type: <c>name:type</c> with types id, string, text, decimal, int, bool, datetime, date, ref:Type, enum:A|B.</summary>
public sealed record DemoField(string Name, string Type)
{
    public bool IsRef => Type.StartsWith("ref:", StringComparison.Ordinal);
    public bool IsEnum => Type.StartsWith("enum:", StringComparison.Ordinal);
    public string RefTarget => Type[4..];
    public string[] EnumValues => Type[5..].Split('|');

    public static DemoField Parse(string spec)
    {
        var colon = spec.IndexOf(':');
        return new DemoField(spec[..colon], spec[(colon + 1)..]);
    }
}

/// <summary>A domain type of a demo project with its fields and a one-line purpose (used in comments and docs).</summary>
public sealed record DemoType(string Name, string Purpose, IReadOnlyList<DemoField> Fields)
{
    public static DemoType Of(string name, string purpose, params string[] fields) => new(name, purpose, fields.Select(DemoField.Parse).ToList());
}

/// <summary>The flavour of generated sources of a demo project.</summary>
public enum DemoStack { DotNetService, ReactApp, GoService, PythonPipeline, ComponentLibrary, FlutterApp }

/// <summary>A demo project: invented, neutral names; the sources are generated (<see cref="DemoSourceWriter"/>) plus handwritten files under corpus/.</summary>
public sealed record DemoProject(
    string Id, string Name, string Description, DemoStack Stack, string Namespace, string Branch, IReadOnlyList<DemoType> Types,
    bool SeparateDocsFolder = false);

public static class DemoProjects
{
    public static readonly IReadOnlyList<DemoProject> All =
    [
        new("payments-gateway", "Payments Gateway", "Card payments, refunds, payouts and webhooks", DemoStack.DotNetService, "Payments", "main",
        [
            DemoType.Of("PaymentIntent", "A customer's intention to pay an amount, from authorization to capture", "Id:id", "MerchantId:ref:Merchant", "CustomerId:string", "Amount:decimal", "Currency:string", "Status:enum:RequiresConfirmation|Authorized|Captured|Canceled|Failed", "IdempotencyKey:string", "CapturedAt:datetime"),
            DemoType.Of("Refund", "A full or partial refund of a captured payment", "Id:id", "PaymentIntentId:ref:PaymentIntent", "Amount:decimal", "Reason:enum:RequestedByCustomer|Duplicate|Fraudulent", "Status:enum:Pending|Succeeded|Failed", "CreatedAt:datetime"),
            DemoType.Of("Merchant", "A business that accepts payments through the gateway", "Id:id", "LegalName:string", "Country:string", "SettlementCurrency:string", "RiskLevel:enum:Low|Elevated|High", "OnboardedAt:datetime"),
            DemoType.Of("Payout", "A transfer of settled funds to a merchant's bank account", "Id:id", "MerchantId:ref:Merchant", "Amount:decimal", "Currency:string", "ScheduledFor:date", "Status:enum:Scheduled|InTransit|Paid|Returned"),
            DemoType.Of("WebhookEndpoint", "A merchant URL that receives signed event notifications", "Id:id", "MerchantId:ref:Merchant", "Url:string", "SigningSecretHash:string", "Enabled:bool"),
            DemoType.Of("WebhookDelivery", "One delivery attempt of an event to a webhook endpoint", "Id:id", "EndpointId:ref:WebhookEndpoint", "EventType:string", "Attempt:int", "ResponseStatus:int", "NextAttemptAt:datetime"),
            DemoType.Of("LedgerEntry", "A double-entry booking of money movements", "Id:id", "PaymentIntentId:ref:PaymentIntent", "Account:string", "Debit:decimal", "Credit:decimal", "PostedAt:datetime"),
            DemoType.Of("Dispute", "A chargeback raised by the card issuer", "Id:id", "PaymentIntentId:ref:PaymentIntent", "Reason:enum:Fraudulent|ProductNotReceived|Duplicate|General", "Amount:decimal", "EvidenceDueBy:date", "Status:enum:NeedsResponse|UnderReview|Won|Lost"),
            DemoType.Of("PaymentMethod", "A stored card or bank account of a customer", "Id:id", "CustomerId:string", "Kind:enum:Card|SepaDebit|BankTransfer", "Last4:string", "ExpiresOn:date"),
        ], SeparateDocsFolder: true),
        new("inventory-service", "Inventory Service", "Stock levels, reservations, replenishment", DemoStack.DotNetService, "Inventory", "main",
        [
            DemoType.Of("Sku", "A sellable product variant", "Id:id", "Code:string", "Title:string", "UnitOfMeasure:string", "Discontinued:bool"),
            DemoType.Of("Warehouse", "A physical location that holds stock", "Id:id", "Name:string", "Region:string", "TimeZone:string"),
            DemoType.Of("StockLevel", "On-hand and reserved quantity of a SKU in a warehouse", "Id:id", "SkuId:ref:Sku", "WarehouseId:ref:Warehouse", "OnHand:int", "Reserved:int", "UpdatedAt:datetime"),
            DemoType.Of("StockReservation", "Quantity held for an order until it ships or expires", "Id:id", "SkuId:ref:Sku", "WarehouseId:ref:Warehouse", "OrderReference:string", "Quantity:int", "ExpiresAt:datetime"),
            DemoType.Of("ReplenishmentOrder", "A purchase order that refills stock from a supplier", "Id:id", "SupplierId:ref:Supplier", "WarehouseId:ref:Warehouse", "Status:enum:Draft|Sent|Confirmed|Received", "ExpectedOn:date"),
            DemoType.Of("Supplier", "A vendor that delivers stock", "Id:id", "Name:string", "LeadTimeDays:int", "Rating:decimal"),
            DemoType.Of("StockMovement", "An audited change of on-hand quantity", "Id:id", "SkuId:ref:Sku", "WarehouseId:ref:Warehouse", "Delta:int", "Cause:enum:Receipt|Shipment|Adjustment|Transfer", "OccurredAt:datetime"),
            DemoType.Of("CycleCount", "A scheduled physical count of a storage zone", "Id:id", "WarehouseId:ref:Warehouse", "Zone:string", "ScheduledFor:date", "Variance:int"),
        ]),
        new("customer-portal", "Customer Portal", "Invoices, subscriptions and support", DemoStack.ReactApp, "portal", "main",
        [
            DemoType.Of("Invoice", "A bill for a billing period", "id:id", "number:string", "issuedOn:date", "dueOn:date", "total:decimal", "status:enum:draft|open|paid|void"),
            DemoType.Of("Subscription", "A recurring plan of the customer", "id:id", "plan:string", "seats:int", "renewsOn:date", "status:enum:trialing|active|pastDue|canceled"),
            DemoType.Of("PaymentMethod", "A saved card or bank account", "id:id", "brand:string", "last4:string", "isDefault:bool"),
            DemoType.Of("SupportTicket", "A support request and its conversation", "id:id", "subject:string", "priority:enum:low|normal|high|urgent", "status:enum:open|pending|solved", "updatedAt:datetime"),
            DemoType.Of("TeamMember", "A user of the customer's organization", "id:id", "name:string", "email:string", "role:enum:owner|admin|member|billing"),
            DemoType.Of("UsageReport", "Metered usage of a billing period", "id:id", "period:string", "apiCalls:int", "storageGb:decimal"),
            DemoType.Of("Address", "A billing or shipping address", "id:id", "line1:string", "city:string", "postalCode:string", "country:string"),
            DemoType.Of("Notification", "An in-app notification", "id:id", "title:string", "body:text", "readAt:datetime"),
        ]),
        new("fleet-tracking-api", "Fleet Tracking API", "Live positions, trips and geofences", DemoStack.GoService, "fleet", "main",
        [
            DemoType.Of("Vehicle", "A truck or van of the fleet", "ID:id", "Plate:string", "Model:string", "Capacity:int", "Active:bool"),
            DemoType.Of("Driver", "A licensed driver", "ID:id", "Name:string", "LicenseClass:string", "Phone:string"),
            DemoType.Of("Trip", "A journey of a vehicle with a driver", "ID:id", "VehicleID:ref:Vehicle", "DriverID:ref:Driver", "StartedAt:datetime", "EndedAt:datetime", "DistanceKm:decimal"),
            DemoType.Of("TelemetryPoint", "A GPS fix with speed and heading", "ID:id", "VehicleID:ref:Vehicle", "Latitude:decimal", "Longitude:decimal", "SpeedKmh:decimal", "RecordedAt:datetime"),
            DemoType.Of("Geofence", "A named area that triggers enter and exit events", "ID:id", "Name:string", "RadiusMeters:int", "Latitude:decimal", "Longitude:decimal"),
            DemoType.Of("MaintenanceTask", "Scheduled service work for a vehicle", "ID:id", "VehicleID:ref:Vehicle", "Kind:enum:Inspection|OilChange|Tires|Brakes", "DueAt:date", "Completed:bool"),
            DemoType.Of("Route", "A planned sequence of stops", "ID:id", "Name:string", "Stops:int", "PlannedKm:decimal"),
            DemoType.Of("Alert", "A notification about speeding, idling or geofence events", "ID:id", "VehicleID:ref:Vehicle", "Kind:enum:Speeding|Idling|GeofenceExit|LowBattery", "RaisedAt:datetime", "Acknowledged:bool"),
        ]),
        new("analytics-pipeline", "Analytics Pipeline", "Batch jobs and SQL models for reporting", DemoStack.PythonPipeline, "pipeline", "main",
        [
            DemoType.Of("orders", "Orders placed in all storefronts", "order_id:id", "customer_id:ref:customers", "ordered_at:datetime", "total_amount:decimal", "channel:string"),
            DemoType.Of("customers", "Customer dimension with first and last order", "customer_id:id", "country:string", "first_order_at:datetime", "lifetime_value:decimal"),
            DemoType.Of("sessions", "Web and app sessions with attribution", "session_id:id", "customer_id:ref:customers", "started_at:datetime", "source:string", "pages:int"),
            DemoType.Of("page_views", "Individual page views of a session", "view_id:id", "session_id:ref:sessions", "path:string", "viewed_at:datetime"),
            DemoType.Of("marketing_spend", "Daily spend per campaign", "spend_id:id", "campaign:string", "spend_date:date", "amount:decimal"),
            DemoType.Of("revenue_daily", "Revenue per day and channel", "revenue_id:id", "revenue_date:date", "channel:string", "gross_revenue:decimal", "refunds:decimal"),
            DemoType.Of("cohort_retention", "Monthly retention per signup cohort", "cohort_id:id", "cohort_month:date", "month_offset:int", "retained_share:decimal"),
            DemoType.Of("product_events", "Product analytics events", "event_id:id", "customer_id:ref:customers", "event_name:string", "occurred_at:datetime"),
        ], SeparateDocsFolder: true),
        new("design-system", "Design System", "Accessible React components and tokens", DemoStack.ComponentLibrary, "ds", "main",
        [
            DemoType.Of("Button", "Triggers an action", "variant:enum:primary|secondary|ghost|danger", "size:enum:sm|md|lg", "disabled:bool", "loading:bool"),
            DemoType.Of("TextField", "Single-line text input with label and hint", "label:string", "hint:string", "error:string", "required:bool"),
            DemoType.Of("Select", "Choose one option from a list", "label:string", "placeholder:string", "disabled:bool"),
            DemoType.Of("Dialog", "Modal dialog with focus trap", "title:string", "open:bool", "dismissible:bool"),
            DemoType.Of("Tabs", "Switch between related views", "orientation:enum:horizontal|vertical", "activationMode:enum:automatic|manual"),
            DemoType.Of("Toast", "Short, non-blocking status message", "tone:enum:neutral|success|warning|danger", "duration:int"),
            DemoType.Of("Tooltip", "Explains a control on hover and focus", "content:string", "placement:enum:top|right|bottom|left", "delay:int"),
            DemoType.Of("DataTable", "Sortable table with sticky header", "caption:string", "dense:bool", "stickyHeader:bool"),
            DemoType.Of("Badge", "Compact status label", "tone:enum:neutral|info|success|warning|danger", "subtle:bool"),
            DemoType.Of("Avatar", "User picture with initials fallback", "name:string", "size:enum:xs|sm|md|lg"),
        ]),
        new("mobile-banking-app", "Mobile Banking App", "Flutter app: accounts, transfers, cards", DemoStack.FlutterApp, "banking", "release/4.2",
        [
            DemoType.Of("Account", "A current or savings account", "id:id", "iban:string", "nickname:string", "balance:decimal", "currency:string"),
            DemoType.Of("Transaction", "A booked or pending account transaction", "id:id", "accountId:ref:Account", "amount:decimal", "counterparty:string", "bookedAt:datetime", "pending:bool"),
            DemoType.Of("Transfer", "A payment order to a beneficiary", "id:id", "fromAccountId:ref:Account", "beneficiaryId:ref:Beneficiary", "amount:decimal", "executeOn:date", "status:enum:draft|scheduled|sent|rejected"),
            DemoType.Of("Card", "A debit or credit card", "id:id", "accountId:ref:Account", "last4:string", "frozen:bool", "expiresOn:date"),
            DemoType.Of("Beneficiary", "A saved payee", "id:id", "name:string", "iban:string", "verified:bool"),
            DemoType.Of("Statement", "A monthly account statement", "id:id", "accountId:ref:Account", "month:date", "openingBalance:decimal", "closingBalance:decimal"),
            DemoType.Of("BudgetGoal", "A monthly spending limit per category", "id:id", "category:string", "limit:decimal", "spent:decimal"),
        ]),
    ];
}
