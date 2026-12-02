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
            const regPayInput = walkInModal.querySelector('[name="registrationPaymentAmount"]');
            const secDep = btn.getAttribute('data-security-deposit') || '';
            if (rentInput) rentInput.value = btn.getAttribute('data-base-rent') || '';
            if (depositInput) depositInput.value = secDep;
            if (regPayInput) regPayInput.value = secDep;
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

    // Guest Pay Rent Online buttons (Cashfree)
    document.querySelectorAll('[data-pay-cashfree-btn]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const invoiceId = btn.getAttribute('data-invoice-id');
            const billingMonth = btn.getAttribute('data-billing-month');
            btn.disabled = true;
            const origText = btn.innerHTML;
            btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span> Creating Order...';

            try {
                const resp = await fetch(`/guest/invoices/${invoiceId}/cashfree-order`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' }
                });
                const order = await resp.json();
                if (!resp.ok) {
                    alert(order.message || 'Could not initiate Cashfree payment.');
                    return;
                }

                if (!order.isSimulated && typeof window.Cashfree === 'function') {
                    const cashfree = window.Cashfree({
                        mode: order.environment === 'production' ? 'production' : 'sandbox'
                    });
                    await cashfree.checkout({
                        paymentSessionId: order.paymentSessionId,
                        redirectTarget: '_self'
                    });
                    return;
                }

                if (!order.isSimulated) {
                    alert('Cashfree JS SDK failed to load. Check internet connectivity and retry.');
                    return;
                }

                const simModalEl = document.getElementById('simulatedCashfreeModal');
                if (simModalEl) {
                    simModalEl.querySelector('form').action = `/guest/invoices/${invoiceId}/simulate-cashfree-payment`;
                    simModalEl.querySelector('[name="orderId"]').value = order.orderId;
                    simModalEl.querySelector('[name="amount"]').value = order.amount;
                    simModalEl.querySelector('[data-cf-sim-order-id]').textContent = order.orderId;
                    simModalEl.querySelector('[data-cf-sim-amount]').textContent = `INR ${Number(order.amount).toFixed(2)}`;
                    simModalEl.querySelector('[data-cf-sim-month]').textContent = billingMonth;
                    new bootstrap.Modal(simModalEl).show();
                }
            } catch (err) {
                alert('Network error initiating Cashfree payment.');
            } finally {
                btn.disabled = false;
                btn.innerHTML = origText;
            }
        });
    });

    // Guest Pay Rent Online buttons (Razorpay)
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

    // Staff Management: Indian 10-digit mobile formatter & validator
    const formatTenDigitIndianMobile = (raw) => {
        let digits = String(raw || '').replace(/\D/g, '');
        if (digits.length === 12 && digits.startsWith('91')) {
            digits = digits.slice(2);
        } else if (digits.length === 11 && digits.startsWith('0')) {
            digits = digits.slice(1);
        }
        digits = digits.slice(0, 10);
        return digits.length > 5 ? `${digits.slice(0, 5)} ${digits.slice(5)}` : digits;
    };

    const isValidIndianMobile = (raw) => {
        const digits = String(raw || '').replace(/\D/g, '');
        return /^[6-9]\d{9}$/.test(digits);
    };

    const staffPhoneInput = document.getElementById('staffPhoneInput');
    if (staffPhoneInput) {
        const syncPhoneValidity = () => {
            staffPhoneInput.value = formatTenDigitIndianMobile(staffPhoneInput.value);
            const digits = staffPhoneInput.value.replace(/\D/g, '');
            if (digits.length === 0) {
                staffPhoneInput.setCustomValidity('Mobile number is required.');
            } else if (!isValidIndianMobile(digits)) {
                staffPhoneInput.setCustomValidity('Enter a valid 10-digit Indian mobile number starting with 6-9.');
            } else {
                staffPhoneInput.setCustomValidity('');
            }
        };
        staffPhoneInput.addEventListener('input', syncPhoneValidity);
        staffPhoneInput.addEventListener('blur', syncPhoneValidity);
    }

    // Staff Add / Edit Modal
    const staffModal = document.getElementById('staffModal');
    const staffForm = document.getElementById('staffForm');
    if (staffModal && staffForm) {
        staffModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const mode = btn.getAttribute('data-mode') || 'add';
            const titleEl = document.getElementById('staffModalTitle');
            const submitBtn = document.getElementById('staffSubmitBtn');

            staffForm.classList.remove('was-validated');
            if (staffPhoneInput) staffPhoneInput.setCustomValidity('');

            if (mode === 'edit') {
                const staffId = btn.getAttribute('data-staff-id');
                staffForm.action = `/owner/staff/${staffId}`;
                if (titleEl) titleEl.innerHTML = '<i class="bi bi-pencil-square me-2 text-primary"></i>Edit Staff Member';
                if (submitBtn) submitBtn.textContent = 'Update Staff Member';

                staffForm.querySelector('[name="fullName"]').value = btn.getAttribute('data-full-name') || '';
                if (staffPhoneInput) {
                    staffPhoneInput.value = formatTenDigitIndianMobile(btn.getAttribute('data-phone') || '');
                }
                staffForm.querySelector('[name="email"]').value = btn.getAttribute('data-email') || '';
                staffForm.querySelector('[name="role"]').value = btn.getAttribute('data-role') || 'Caretaker';
                staffForm.querySelector('[name="propertyId"]').value = btn.getAttribute('data-property-id') || '';
                staffForm.querySelector('[name="shiftTimings"]').value = btn.getAttribute('data-shift-timings') || '';
                staffForm.querySelector('[name="monthlySalary"]').value = btn.getAttribute('data-monthly-salary') || '';
                staffForm.querySelector('[name="joiningDate"]').value = btn.getAttribute('data-joining-date') || '';
                staffForm.querySelector('[name="idProofType"]').value = btn.getAttribute('data-id-proof-type') || '';
                staffForm.querySelector('[name="idProofNumber"]').value = btn.getAttribute('data-id-proof-number') || '';
                staffForm.querySelector('[name="isActive"]').checked = btn.getAttribute('data-is-active') === 'true';
            } else {
                staffForm.action = '/owner/staff';
                if (titleEl) titleEl.innerHTML = '<i class="bi bi-person-plus-fill me-2 text-primary"></i>Add Staff Member';
                if (submitBtn) submitBtn.textContent = 'Save Staff Member';
                staffForm.reset();
                staffForm.querySelector('[name="joiningDate"]').value = new Date().toISOString().slice(0, 10);
                staffForm.querySelector('[name="isActive"]').checked = true;
            }
        });

        staffForm.addEventListener('submit', (e) => {
            if (staffPhoneInput) {
                staffPhoneInput.value = formatTenDigitIndianMobile(staffPhoneInput.value);
                if (!isValidIndianMobile(staffPhoneInput.value)) {
                    staffPhoneInput.setCustomValidity('Enter a valid 10-digit Indian mobile number starting with 6-9.');
                } else {
                    staffPhoneInput.setCustomValidity('');
                }
            }
            if (!staffForm.checkValidity()) {
                e.preventDefault();
                e.stopPropagation();
                staffForm.classList.add('was-validated');
                return;
            }
            if (staffPhoneInput) {
                staffPhoneInput.value = staffPhoneInput.value.replace(/\D/g, '');
            }
        });
    }

    // Staff Remove Confirmation Modal
    const deleteStaffModal = document.getElementById('deleteStaffModal');
    if (deleteStaffModal) {
        deleteStaffModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const staffId = btn.getAttribute('data-staff-id');
            const staffName = btn.getAttribute('data-staff-name') || 'this staff member';
            const form = document.getElementById('deleteStaffForm');
            const nameEl = document.getElementById('deleteStaffName');
            if (form) form.action = `/owner/staff/${staffId}/delete`;
            if (nameEl) nameEl.textContent = staffName;
        });
    }

    // Staff Directory Live Search & Filters
    const staffSearchInput = document.getElementById('staffSearchInput');
    const staffPropertyFilter = document.getElementById('staffPropertyFilter');
    const staffRoleFilter = document.getElementById('staffRoleFilter');
    const staffStatusFilter = document.getElementById('staffStatusFilter');
    const staffResetBtn = document.getElementById('staffResetFiltersBtn');
    const staffRows = document.querySelectorAll('#staffTableBody tr.staff-row');
    const staffVisibleCount = document.getElementById('staffVisibleCount');
    const staffFilterEmptyRow = document.getElementById('staffFilterEmptyRow');

    if (staffRows.length > 0) {
        const applyStaffFilters = () => {
            const query = (staffSearchInput?.value || '').trim().toLowerCase();
            const propId = staffPropertyFilter?.value || '';
            const role = staffRoleFilter?.value || '';
            const status = staffStatusFilter?.value || '';

            let visible = 0;
            staffRows.forEach((row) => {
                const matchSearch = !query || (row.getAttribute('data-search') || '').includes(query);
                const matchProp = !propId || row.getAttribute('data-property-id') === propId;
                const matchRole = !role || row.getAttribute('data-role') === role;
                const matchStatus = !status || row.getAttribute('data-status') === status;

                const show = matchSearch && matchProp && matchRole && matchStatus;
                row.classList.toggle('d-none', !show);
                if (show) visible += 1;
            });

            if (staffVisibleCount) staffVisibleCount.textContent = String(visible);
            if (staffFilterEmptyRow) staffFilterEmptyRow.classList.toggle('d-none', visible > 0);
        };

        [staffSearchInput, staffPropertyFilter, staffRoleFilter, staffStatusFilter].forEach((el) => {
            if (!el) return;
            el.addEventListener(el.tagName === 'INPUT' ? 'input' : 'change', applyStaffFilters);
        });

        if (staffResetBtn) {
            staffResetBtn.addEventListener('click', () => {
                if (staffSearchInput) staffSearchInput.value = '';
                if (staffPropertyFilter) staffPropertyFilter.value = '';
                if (staffRoleFilter) staffRoleFilter.value = '';
                if (staffStatusFilter) staffStatusFilter.value = '';
                applyStaffFilters();
            });
        }

        applyStaffFilters();
    }

    // Payment Mode Step (Online vs Cash + Cash Received toggle)
    document.querySelectorAll('[data-payment-mode-group]').forEach((group) => {
        const cashBox = group.querySelector('[data-cash-received-box]');
        const onlineBox = group.querySelector('[data-online-info-box]');
        const radios = group.querySelectorAll('[data-payment-mode-radio]');

        const syncMode = () => {
            const selected = Array.from(radios).find(r => r.checked)?.value || 'Cash';
            const isOnline = selected === 'Online';
            if (cashBox) cashBox.classList.toggle('d-none', isOnline);
            if (onlineBox) onlineBox.classList.toggle('d-none', !isOnline);
        };

        radios.forEach(r => r.addEventListener('change', syncMode));
        syncMode();
    });

    // Copy Cashfree Link Buttons (both target input and inline data-copy-text)
    const copyTextWithFeedback = async (btn, text) => {
        if (!text) return;
        const originalHtml = btn.innerHTML;
        try {
            if (navigator.clipboard && window.isSecureContext) {
                await navigator.clipboard.writeText(text);
            } else {
                const ta = document.createElement('textarea');
                ta.value = text;
                ta.style.position = 'fixed';
                ta.style.opacity = '0';
                document.body.appendChild(ta);
                ta.select();
                document.execCommand('copy');
                document.body.removeChild(ta);
            }
            btn.innerHTML = '<i class="bi bi-check2 me-1"></i>Copied!';
            setTimeout(() => {
                btn.innerHTML = originalHtml;
            }, 1800);
        } catch {
            alert('Copy failed — please copy the link manually.');
        }
    };

    document.querySelectorAll('[data-copy-link-btn]').forEach((btn) => {
        btn.addEventListener('click', () => {
            const targetId = btn.getAttribute('data-copy-target');
            const input = targetId ? document.getElementById(targetId) : null;
            if (input) {
                input.select();
                copyTextWithFeedback(btn, input.value);
            }
        });
    });

    document.querySelectorAll('[data-copy-text]').forEach((btn) => {
        btn.addEventListener('click', () => {
            copyTextWithFeedback(btn, btn.getAttribute('data-copy-text') || '');
        });
    });

    // Auto-open Cashfree Payment Link Confirmation modal when present
    const cfLinkModalEl = document.getElementById('cashfreeLinkConfirmModal');
    if (cfLinkModalEl && window.bootstrap) {
        new bootstrap.Modal(cfLinkModalEl).show();
    }

    // Printable Payment Receipt Modal population
    const receiptModal = document.getElementById('paymentReceiptModal');
    if (receiptModal) {
        receiptModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const setText = (selector, val) => {
                const el = receiptModal.querySelector(selector);
                if (el) el.textContent = val || '-';
            };
            setText('[data-rcpt-property]', btn.getAttribute('data-property-name') || 'PG Management System');
            setText('[data-rcpt-id]', btn.getAttribute('data-receipt-id'));
            setText('[data-rcpt-guest]', btn.getAttribute('data-guest-name'));
            setText('[data-rcpt-phone]', btn.getAttribute('data-guest-phone'));
            setText('[data-rcpt-room]', btn.getAttribute('data-room-bed'));
            setText('[data-rcpt-purpose]', btn.getAttribute('data-purpose'));
            setText('[data-rcpt-mode]', btn.getAttribute('data-mode'));
            setText('[data-rcpt-tx]', btn.getAttribute('data-tx-id'));
            setText('[data-rcpt-date]', btn.getAttribute('data-paid-date'));
            setText('[data-rcpt-amount]', btn.getAttribute('data-amount'));
            setText('[data-rcpt-status]', btn.getAttribute('data-status') || 'Paid');
        });
    }
});
