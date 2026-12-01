document.addEventListener('DOMContentLoaded', () => {
    // Book Bed Modal
    const bookModal = document.getElementById('bookBedModal');
    if (bookModal) {
        bookModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            bookModal.querySelector('[name="bedId"]').value = btn.getAttribute('data-bed-id') || '';
            const labelEl = bookModal.querySelector('[data-bed-label]');
            if (labelEl) {
                labelEl.textContent = btn.getAttribute('data-bed-label') || '';
            }
        });
    }

    // Walk-in Check-In Modal
    const walkInModal = document.getElementById('walkInCheckInModal');
    if (walkInModal) {
        walkInModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            walkInModal.querySelector('[name="bedId"]').value = btn.getAttribute('data-bed-id') || '';
            const rentInput = walkInModal.querySelector('[name="agreedMonthlyRent"]');
            const depositInput = walkInModal.querySelector('[name="depositPaid"]');
            if (rentInput) rentInput.value = btn.getAttribute('data-base-rent') || '';
            if (depositInput) depositInput.value = btn.getAttribute('data-security-deposit') || '';
            const labelEl = walkInModal.querySelector('[data-bed-label]');
            if (labelEl) {
                labelEl.textContent = btn.getAttribute('data-bed-label') || '';
            }
        });
    }

    // Booking Convert Check-In Modal
    const convertModal = document.getElementById('convertBookingModal');
    if (convertModal) {
        convertModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const bookingId = btn.getAttribute('data-booking-id');
            const form = convertModal.querySelector('form');
            if (form) {
                form.action = `/ops/bookings/${bookingId}/check-in`;
            }
            convertModal.querySelector('[name="fullName"]').value = btn.getAttribute('data-guest-name') || '';
            convertModal.querySelector('[name="phone"]').value = btn.getAttribute('data-guest-phone') || '';
            convertModal.querySelector('[name="agreedMonthlyRent"]').value = btn.getAttribute('data-base-rent') || '';
            convertModal.querySelector('[name="depositPaid"]').value = btn.getAttribute('data-token-amount') || '';
            const labelEl = convertModal.querySelector('[data-bed-label]');
            if (labelEl) {
                labelEl.textContent = btn.getAttribute('data-bed-label') || '';
            }
        });
    }

    // Check-Out Modal
    const checkOutModal = document.getElementById('checkOutModal');
    if (checkOutModal) {
        checkOutModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const stayId = btn.getAttribute('data-stay-id');
            const form = checkOutModal.querySelector('form');
            if (form) {
                form.action = `/ops/stays/${stayId}/check-out`;
            }
            const infoEl = checkOutModal.querySelector('[data-stay-summary]');
            if (infoEl) {
                infoEl.textContent = `${btn.getAttribute('data-guest-name') || ''} (${btn.getAttribute('data-bed-label') || ''})`;
            }
        });
    }

    // Edit Invoice Charges Modal
    const chargesModal = document.getElementById('editChargesModal');
    if (chargesModal) {
        chargesModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const invoiceId = btn.getAttribute('data-invoice-id');
            chargesModal.querySelector('form').action = `/ops/invoices/${invoiceId}/charges`;
            chargesModal.querySelector('[name="electricityCharges"]').value = btn.getAttribute('data-electricity') || '0';
            chargesModal.querySelector('[name="otherCharges"]').value = btn.getAttribute('data-other') || '0';
            chargesModal.querySelector('[name="lateFee"]').value = btn.getAttribute('data-late-fee') || '0';
            chargesModal.querySelector('[name="discount"]').value = btn.getAttribute('data-discount') || '0';
        });
    }

    // Manual Payment Modal
    const manualPayModal = document.getElementById('manualPaymentModal');
    if (manualPayModal) {
        manualPayModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const invoiceId = btn.getAttribute('data-invoice-id');
            manualPayModal.querySelector('form').action = `/ops/invoices/${invoiceId}/manual-payment`;
            manualPayModal.querySelector('[name="amount"]').value = btn.getAttribute('data-balance-due') || '';
            const labelEl = manualPayModal.querySelector('[data-invoice-label]');
            if (labelEl) {
                labelEl.textContent = `${btn.getAttribute('data-guest-name') || ''} — ${btn.getAttribute('data-billing-month') || ''}`;
            }
        });
    }

    // Pro-Rata Rent Calculator Form
    const proRataForm = document.getElementById('proRataPreviewForm');
    if (proRataForm) {
        proRataForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const resultBox = document.getElementById('proRataPreviewResult');
            const payload = {
                agreedMonthlyRent: Number(proRataForm.querySelector('[name="agreedMonthlyRent"]').value),
                checkInDate: proRataForm.querySelector('[name="checkInDate"]').value,
                billingMonth: proRataForm.querySelector('[name="billingMonth"]').value
            };

            try {
                const resp = await fetch('/ops/invoices/preview-pro-rata', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(payload)
                });
                const data = await resp.json();
                if (!resp.ok) {
                    resultBox.innerHTML = `<div class="alert alert-danger py-2 mb-0">${data.message || 'Calculation failed'}</div>`;
                    return;
                }
                resultBox.innerHTML = `
                    <div class="alert alert-primary py-2 mb-0 d-flex flex-wrap justify-content-between align-items-center gap-2">
                        <span><strong>${data.billingMonth}</strong>: ${data.billableDays}/${data.daysInMonth} billable days (${data.periodStart} to ${data.periodEnd})</span>
                        <span class="fs-5 fw-bold">INR ${Number(data.calculatedBaseRent).toFixed(2)}</span>
                    </div>`;
            } catch (err) {
                resultBox.innerHTML = `<div class="alert alert-danger py-2 mb-0">Unable to calculate pro-rata rent.</div>`;
            }
        });
    }

    // Guest Pay Rent Online buttons
    document.querySelectorAll('[data-pay-invoice-btn]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const invoiceId = btn.getAttribute('data-invoice-id');
            const billingMonth = btn.getAttribute('data-billing-month');
            btn.disabled = true;
            const origText = btn.innerHTML;
            btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span> Creating Order...';

            try {
                const resp = await fetch(`/guest/invoices/${invoiceId}/razorpay-order`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' }
                });
                const order = await resp.json();
                if (!resp.ok) {
                    alert(order.message || 'Could not initiate payment.');
                    btn.disabled = false;
                    btn.innerHTML = origText;
                    return;
                }

                if (!order.isSimulated && window.Razorpay) {
                    const rzp = new window.Razorpay({
                        key: order.keyId,
                        amount: order.amountInPaise,
                        currency: order.currency,
                        name: 'PG Management System',
                        description: `Rent Invoice (${billingMonth})`,
                        order_id: order.orderId,
                        handler: function () {
                            window.location.reload();
                        }
                    });
                    rzp.open();
                    btn.disabled = false;
                    btn.innerHTML = origText;
                    return;
                }

                // Open simulated Razorpay checkout modal for dev/test environments
                const simModalEl = document.getElementById('simulatedRazorpayModal');
                if (simModalEl) {
                    simModalEl.querySelector('form').action = `/guest/invoices/${invoiceId}/simulate-payment`;
                    simModalEl.querySelector('[name="orderId"]').value = order.orderId;
                    simModalEl.querySelector('[name="amountInPaise"]').value = order.amountInPaise;
                    simModalEl.querySelector('[data-sim-order-id]').textContent = order.orderId;
                    simModalEl.querySelector('[data-sim-amount]').textContent = `INR ${Number(order.amount).toFixed(2)}`;
                    simModalEl.querySelector('[data-sim-month]').textContent = billingMonth;
                    new bootstrap.Modal(simModalEl).show();
                }
            } catch (err) {
                alert('Network error initiating Razorpay payment.');
            } finally {
                btn.disabled = false;
                btn.innerHTML = origText;
            }
        });
    });
});
