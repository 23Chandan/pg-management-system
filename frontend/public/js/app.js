window.normalizeWhatsAppPhone = function (phone) {
    let cleanPhone = String(phone || '').replace(/[\s+\-()]/g, '').replace(/\D/g, '');
    if (cleanPhone.length === 11 && cleanPhone.startsWith('0')) {
        cleanPhone = cleanPhone.slice(1);
    }
    if (cleanPhone.length === 10) {
        cleanPhone = `91${cleanPhone}`;
    }
    return cleanPhone;
};

window.buildWhatsAppLink = function (phone, message) {
    const cleanPhone = window.normalizeWhatsAppPhone(phone);
    if (!cleanPhone) return '';
    return `https://wa.me/${cleanPhone}?text=${encodeURIComponent(String(message || ''))}`;
};

document.addEventListener('DOMContentLoaded', () => {
    // Optionally auto-open wa.me share link after invite submission
    const waShareBanner = document.getElementById('whatsAppShareBanner');
    if (waShareBanner && waShareBanner.getAttribute('data-auto-open-wa-link') === 'true') {
        const waUrl = waShareBanner.getAttribute('data-wa-url');
        if (waUrl) {
            try {
                window.open(waUrl, '_blank', 'noopener,noreferrer');
            } catch {
                // Popup blockers are handled gracefully via the prominent green button
            }
        }
    }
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
        let heldDeposit = 0;
        const deductionInput = checkOutModal.querySelector('[name="damageDeductionAmount"]');
        const refundInput = checkOutModal.querySelector('[name="depositRefundedAmount"]');

        if (deductionInput && refundInput) {
            deductionInput.addEventListener('input', () => {
                const ded = Math.max(0, Number(deductionInput.value || 0));
                refundInput.value = Math.max(0, heldDeposit - ded).toFixed(2);
            });
        }

        checkOutModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const stayId = btn.getAttribute('data-stay-id');
            heldDeposit = Number(btn.getAttribute('data-deposit-paid') || 0);
            const form = checkOutModal.querySelector('form');
            if (form) {
                form.action = `/ops/stays/${stayId}/check-out`;
            }
            const infoEl = checkOutModal.querySelector('[data-stay-summary]');
            if (infoEl) {
                infoEl.textContent = `${btn.getAttribute('data-guest-name') || ''} (${btn.getAttribute('data-bed-label') || ''})`;
            }
            const depositHeldEl = checkOutModal.querySelector('[data-deposit-held]');
            if (depositHeldEl) {
                depositHeldEl.textContent = `INR ${heldDeposit.toFixed(2)}`;
            }
            if (deductionInput) deductionInput.value = '0';
            if (refundInput) refundInput.value = heldDeposit.toFixed(2);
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

    // Auto-sync pending Cashfree online payments across dashboards
    const autoSyncContainer = document.querySelector('[data-auto-sync-pending="true"]');
    if (autoSyncContainer) {
        const syncUrl = autoSyncContainer.getAttribute('data-sync-url');
        if (syncUrl) {
            let syncInFlight = false;
            const pollPendingPayments = async () => {
                if (syncInFlight || document.hidden) return;
                syncInFlight = true;
                try {
                    const resp = await fetch(syncUrl, {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' }
                    });
                    if (resp.ok) {
                        const data = await resp.json();
                        if (data && Number(data.newlyPaidCount) > 0) {
                            window.location.reload();
                            return;
                        }
                    }
                } catch {
                    // Ignore transient network errors during background poll
                } finally {
                    syncInFlight = false;
                }
            };

            setTimeout(pollPendingPayments, 2500);
            setInterval(pollPendingPayments, 5000);
        }
    }

    // Pay Staff Salary Modal
    const paySalaryModal = document.getElementById('paySalaryModal');
    if (paySalaryModal) {
        paySalaryModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const staffId = btn.getAttribute('data-staff-id');
            const form = document.getElementById('paySalaryForm');
            if (form) {
                form.action = `/owner/staff/${staffId}/pay-salary`;
            }
            const nameEl = document.getElementById('paySalaryStaffName');
            if (nameEl) nameEl.textContent = btn.getAttribute('data-staff-name') || '';
            const amountEl = document.getElementById('paySalaryAmount');
            if (amountEl) amountEl.value = btn.getAttribute('data-monthly-salary') || '';
        });
    }

    // Offline UPI Proof Modal & Base64 Image Reader
    const upiProofModal = document.getElementById('upiProofModal');
    if (upiProofModal) {
        upiProofModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const invoiceId = btn.getAttribute('data-invoice-id');
            const form = document.getElementById('upiProofForm');
            if (form) form.action = `/guest/invoices/${invoiceId}/upi-proof`;
            const monthEl = upiProofModal.querySelector('[data-upi-month]');
            if (monthEl) monthEl.textContent = btn.getAttribute('data-billing-month') || '';
            const amountEl = upiProofModal.querySelector('[name="amount"]');
            if (amountEl) amountEl.value = btn.getAttribute('data-balance-due') || '';
            const hiddenBase64 = document.getElementById('upiProofImageBase64');
            if (hiddenBase64) hiddenBase64.value = '';
            const fileInput = document.getElementById('upiProofFileInput');
            if (fileInput) fileInput.value = '';
        });

        const fileInput = document.getElementById('upiProofFileInput');
        const hiddenBase64 = document.getElementById('upiProofImageBase64');
        if (fileInput && hiddenBase64) {
            fileInput.addEventListener('change', () => {
                const file = fileInput.files && fileInput.files[0];
                if (!file) {
                    hiddenBase64.value = '';
                    return;
                }
                const reader = new FileReader();
                reader.onload = () => {
                    hiddenBase64.value = typeof reader.result === 'string' ? reader.result : '';
                };
                reader.readAsDataURL(file);
            });
        }
    }

    // Initialize Lucide icons
    if (window.lucide && typeof window.lucide.createIcons === 'function') {
        window.lucide.createIcons();
    }

    // Collapsible Sidebar persistence
    const shell = document.getElementById('pgmsAppShell');
    const collapseBtn = document.getElementById('sidebarCollapseBtn');
    if (shell && localStorage.getItem('pgmsSidebarCollapsed') === 'true') {
        shell.classList.add('sidebar-collapsed');
    }
    if (shell && collapseBtn) {
        collapseBtn.addEventListener('click', () => {
            shell.classList.toggle('sidebar-collapsed');
            localStorage.setItem('pgmsSidebarCollapsed', shell.classList.contains('sidebar-collapsed') ? 'true' : 'false');
        });
    }

    // Owner Revenue vs Expense Chart.js
    const ownerChartCanvas = document.getElementById('ownerRevenueExpenseChart');
    if (ownerChartCanvas && window.Chart) {
        try {
            const labels = JSON.parse(ownerChartCanvas.getAttribute('data-labels') || '[]');
            const revenue = JSON.parse(ownerChartCanvas.getAttribute('data-revenue') || '[]');
            const expenses = JSON.parse(ownerChartCanvas.getAttribute('data-expenses') || '[]');
            new window.Chart(ownerChartCanvas, {
                type: 'bar',
                data: {
                    labels,
                    datasets: [
                        {
                            label: 'Revenue (INR)',
                            data: revenue,
                            backgroundColor: '#4F46E5',
                            borderRadius: 6
                        },
                        {
                            label: 'Expenses & Payroll (INR)',
                            data: expenses,
                            backgroundColor: '#F59E0B',
                            borderRadius: 6
                        }
                    ]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: {
                        legend: { position: 'bottom' }
                    },
                    scales: {
                        y: {
                            beginAtZero: true,
                            grid: { color: '#E2E8F0' }
                        },
                        x: {
                            grid: { display: false }
                        }
                    }
                }
            });
        } catch {
            // Ignore chart parse errors
        }
    }

    // SuperAdmin Assign Guest Modal
    const assignGuestModal = document.getElementById('assignGuestModal');
    if (assignGuestModal) {
        assignGuestModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const ownerNameEl = document.getElementById('assignGuestOwnerName');
            if (ownerNameEl) ownerNameEl.textContent = btn.getAttribute('data-owner-name') || '';
        });
    }

    // Visual Bed Matrix Slide-Over Drawer
    const bedDrawerEl = document.getElementById('bedDetailDrawer');
    if (bedDrawerEl && window.bootstrap) {
        const bedDrawer = bootstrap.Offcanvas.getOrCreateInstance(bedDrawerEl);
        const setDrawerText = (id, text) => {
            const el = document.getElementById(id);
            if (el) el.textContent = text || '-';
        };
        const makePostForm = (actionUrl, hiddenFields, btnClass, btnText) => {
            const form = document.createElement('form');
            form.method = 'POST';
            form.action = actionUrl;
            Object.entries(hiddenFields).forEach(([k, v]) => {
                const input = document.createElement('input');
                input.type = 'hidden';
                input.name = k;
                input.value = v;
                form.appendChild(input);
            });
            const submitBtn = document.createElement('button');
            submitBtn.type = 'submit';
            submitBtn.className = btnClass;
            submitBtn.textContent = btnText;
            form.appendChild(submitBtn);
            return form;
        };
        const makeModalButton = (modalSelector, attrs, btnClass, btnText) => {
            const b = document.createElement('button');
            b.type = 'button';
            b.className = btnClass;
            b.textContent = btnText;
            b.setAttribute('data-bs-toggle', 'modal');
            b.setAttribute('data-bs-target', modalSelector);
            Object.entries(attrs).forEach(([k, v]) => b.setAttribute(k, v));
            b.addEventListener('click', () => bedDrawer.hide());
            return b;
        };

        const openBedDrawer = (tile) => {
            const bedId = tile.getAttribute('data-bed-id') || '';
            const bedLabel = tile.getAttribute('data-bed-label') || '';
            const status = tile.getAttribute('data-bed-status') || 'Available';
            const roomNumber = tile.getAttribute('data-room-number') || '';
            const propertyName = tile.getAttribute('data-property-name') || '';
            const sharing = tile.getAttribute('data-sharing-type') || '';
            const baseRent = tile.getAttribute('data-base-rent') || '0';
            const depositRaw = tile.getAttribute('data-security-deposit') || '';
            const deposit = depositRaw !== '' ? depositRaw : '0';
            const isAc = tile.getAttribute('data-is-ac') === 'true';
            const hasAttachedBath = tile.getAttribute('data-attached-bath') === 'true';
            const returnTo = tile.getAttribute('data-return-to') || '/';

            const statusPill = document.getElementById('drawerBedStatusPill');
            if (statusPill) {
                statusPill.className = `status-pill pill-${status} mb-1`;
                statusPill.textContent = status;
            }
            const facTags = [sharing, isAc ? 'AC' : 'Non-AC', hasAttachedBath ? 'Attached Bath' : 'Common Bath'].filter(Boolean).join(' · ');
            setDrawerText('bedDetailDrawerLabel', `Bed ${bedLabel}`);
            setDrawerText('drawerBedSub', `${propertyName} · Room ${roomNumber}`);
            setDrawerText('drawerSharing', facTags);
            setDrawerText('drawerRent', `INR ${Number(baseRent).toLocaleString('en-IN')}`);
            setDrawerText('drawerDeposit', depositRaw !== '' ? `INR ${Number(depositRaw).toLocaleString('en-IN')}` : 'Set per guest');
            setDrawerText('drawerProperty', propertyName);

            const occPanel = document.getElementById('drawerOccupantPanel');
            const actionsPanel = document.getElementById('drawerActionsPanel');
            if (actionsPanel) actionsPanel.innerHTML = '';

            if (status === 'Occupied') {
                const stayId = tile.getAttribute('data-stay-id') || '';
                const guestName = tile.getAttribute('data-guest-name') || '';
                const guestPhone = tile.getAttribute('data-guest-phone') || '';
                const checkInDate = tile.getAttribute('data-checkin-date') || '';
                const agreedRent = tile.getAttribute('data-agreed-rent') || baseRent;

                if (occPanel) occPanel.classList.remove('d-none');
                setDrawerText('drawerOccupantHeading', 'Active Tenant');
                setDrawerText('drawerPersonName', guestName);
                setDrawerText('drawerPersonPhone', guestPhone);
                setDrawerText('drawerPersonMeta', `Checked in: ${checkInDate} · Agreed Rent: INR ${Number(agreedRent).toLocaleString('en-IN')}/mo`);

                if (actionsPanel && stayId) {
                    actionsPanel.appendChild(makeModalButton('#checkOutModal', {
                        'data-stay-id': stayId,
                        'data-guest-name': guestName,
                        'data-bed-label': bedLabel,
                        'data-deposit-paid': deposit
                    }, 'btn btn-danger', 'Check-Out & Deposit Settlement'));
                }
            } else if (status === 'Reserved') {
                const bookingId = tile.getAttribute('data-booking-id') || '';
                const inviteId = tile.getAttribute('data-invite-id') || '';
                if (bookingId) {
                    const bGuest = tile.getAttribute('data-booking-guest') || '';
                    const bPhone = tile.getAttribute('data-booking-phone') || '';
                    const bDate = tile.getAttribute('data-booking-date') || '';
                    const bToken = tile.getAttribute('data-booking-token') || '0';
                    const bPayStatus = tile.getAttribute('data-booking-pay-status') || 'Pending';

                    if (occPanel) occPanel.classList.remove('d-none');
                    setDrawerText('drawerOccupantHeading', 'Reserved Advance Booking');
                    setDrawerText('drawerPersonName', bGuest);
                    setDrawerText('drawerPersonPhone', bPhone);
                    setDrawerText('drawerPersonMeta', `Expected: ${bDate} · Token: INR ${Number(bToken).toLocaleString('en-IN')} (${bPayStatus})`);

                    if (actionsPanel) {
                        actionsPanel.appendChild(makeModalButton('#convertBookingModal', {
                            'data-booking-id': bookingId,
                            'data-bed-label': bedLabel,
                            'data-guest-name': bGuest,
                            'data-guest-phone': bPhone,
                            'data-base-rent': baseRent,
                            'data-token-amount': bToken
                        }, 'btn btn-success', 'Convert Booking to Check-In'));
                        actionsPanel.appendChild(makePostForm(`/ops/bookings/${bookingId}/cancel`, { returnTo }, 'btn btn-outline-danger w-100', 'Cancel Booking'));
                    }
                } else if (inviteId) {
                    const iGuest = tile.getAttribute('data-invite-guest') || '';
                    const iPhone = tile.getAttribute('data-invite-phone') || '';
                    const iDate = tile.getAttribute('data-invite-date') || '';
                    const iToken = tile.getAttribute('data-invite-token') || '';

                    if (occPanel) occPanel.classList.remove('d-none');
                    setDrawerText('drawerOccupantHeading', 'Pending WhatsApp Self-Onboarding');
                    setDrawerText('drawerPersonName', iGuest);
                    setDrawerText('drawerPersonPhone', iPhone);
                    setDrawerText('drawerPersonMeta', `Check-In: ${iDate} · Awaiting guest KYC submission`);

                    if (actionsPanel) {
                        const onboardUrl = `${window.location.origin}/onboard/${encodeURIComponent(iToken)}`;
                        const inviteMsg = `Welcome to ${propertyName}, ${iGuest}! Your bed (${roomNumber}-${bedLabel}) is reserved. Please complete your registration here: ${onboardUrl}`;
                        const waShareUrl = window.buildWhatsAppLink(iPhone, inviteMsg);
                        if (waShareUrl) {
                            const waBtn = document.createElement('a');
                            waBtn.href = waShareUrl;
                            waBtn.target = '_blank';
                            waBtn.rel = 'noopener noreferrer';
                            waBtn.className = 'btn btn-success fw-semibold w-100';
                            waBtn.innerHTML = '<i class="bi bi-whatsapp me-1"></i>Send on WhatsApp';
                            actionsPanel.appendChild(waBtn);
                        }
                        const openLink = document.createElement('a');
                        openLink.href = `/onboard/${encodeURIComponent(iToken)}`;
                        openLink.target = '_blank';
                        openLink.className = 'btn btn-outline-primary w-100';
                        openLink.textContent = 'Open Self-Onboarding Link';
                        actionsPanel.appendChild(openLink);
                        actionsPanel.appendChild(makePostForm(`/ops/onboarding/${inviteId}/cancel`, { returnTo }, 'btn btn-outline-danger w-100', 'Cancel Invite & Release Bed'));
                    }
                }
            } else if (status === 'Available') {
                if (occPanel) occPanel.classList.add('d-none');
                if (actionsPanel) {
                    actionsPanel.appendChild(makeModalButton('#walkInCheckInModal', {
                        'data-bed-id': bedId,
                        'data-bed-label': bedLabel,
                        'data-base-rent': baseRent,
                        'data-security-deposit': deposit
                    }, 'btn btn-primary', 'Direct Walk-In Check-In'));
                    actionsPanel.appendChild(makeModalButton('#bookBedModal', {
                        'data-bed-id': bedId,
                        'data-bed-label': bedLabel
                    }, 'btn btn-warning', 'Reserve Bed (Advance Booking)'));
                    actionsPanel.appendChild(makePostForm(`/ops/beds/${bedId}/status`, { returnTo, status: 'Maintenance' }, 'btn btn-outline-secondary w-100', 'Mark Under Maintenance'));
                }
            } else {
                if (occPanel) occPanel.classList.add('d-none');
                if (actionsPanel) {
                    actionsPanel.appendChild(makePostForm(`/ops/beds/${bedId}/status`, { returnTo, status: 'Available' }, 'btn btn-success w-100', 'Mark Bed Available'));
                }
            }

            bedDrawer.show();
        };

        document.querySelectorAll('[data-bed-drawer-trigger]').forEach((tile) => {
            tile.addEventListener('click', () => openBedDrawer(tile));
            tile.addEventListener('keydown', (e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                    e.preventDefault();
                    openBedDrawer(tile);
                }
            });
        });
    }

    // Add Room & Beds: Sync Sharing Type -> Number of Beds
    document.querySelectorAll('[data-add-room-form]').forEach((form) => {
        const sharingSel = form.querySelector('[data-sharing-select]');
        const bedCountInput = form.querySelector('[data-bed-count-input]');
        if (sharingSel && bedCountInput) {
            const syncBeds = () => {
                const selectedOpt = sharingSel.options[sharingSel.selectedIndex];
                const bedsVal = selectedOpt ? selectedOpt.getAttribute('data-beds') : '';
                if (bedsVal) {
                    bedCountInput.value = bedsVal;
                }
            };
            sharingSel.addEventListener('change', syncBeds);
            syncBeds();
        }
    });

    // Two-Mode Guest Onboarding Wizard
    const onboardForm = document.getElementById('twoModeOnboardingForm');
    if (onboardForm) {
        const propSelect = document.getElementById('onbPropertySelect');
        const bedSelect = document.getElementById('onbBedSelect');
        const rentInput = document.getElementById('onbMonthlyRent');
        const depositInput = document.getElementById('onbSecurityDeposit');
        const nameInput = onboardForm.querySelector('[data-guest-name-input]');
        const manualSection = document.getElementById('manualOnboardingDetailsSection');
        const selfSection = document.getElementById('selfOnboardingInfoSection');
        const summaryEl = document.getElementById('onbPayableSummaryText');
        const submitBtn = document.getElementById('onbSubmitBtn');
        const manualRequiredFields = onboardForm.querySelectorAll('[data-manual-required]');

        const allBedOptions = bedSelect
            ? Array.from(bedSelect.querySelectorAll('option')).filter(opt => opt.value !== '')
            : [];

        const filterBedsByProperty = () => {
            if (!bedSelect || !propSelect) return;
            const selectedProp = propSelect.value;
            let firstVisible = null;
            allBedOptions.forEach((opt) => {
                const matches = !selectedProp || opt.getAttribute('data-property-id') === selectedProp;
                opt.hidden = !matches;
                opt.disabled = !matches;
                if (matches && !firstVisible) firstVisible = opt;
            });
            const currentOpt = bedSelect.options[bedSelect.selectedIndex];
            if (!currentOpt || currentOpt.hidden) {
                bedSelect.value = firstVisible ? firstVisible.value : '';
            }
            syncBedRent();
        };

        const syncBedRent = () => {
            if (!bedSelect || !rentInput) return;
            const selectedOpt = bedSelect.options[bedSelect.selectedIndex];
            const rent = selectedOpt ? selectedOpt.getAttribute('data-rent') : '';
            if (rent) {
                rentInput.value = rent;
            }
            updatePayableSummary();
        };

        const updatePayableSummary = () => {
            if (!summaryEl) return;
            const rent = Number(rentInput?.value || 0);
            const deposit = Number(depositInput?.value || 0);
            const optRadio = onboardForm.querySelector('input[name="initialPaymentOption"]:checked');
            const isRentAndDep = !optRadio || optRadio.value === 'RentAndDeposit';
            const total = isRentAndDep ? rent + deposit : rent;
            summaryEl.textContent = isRentAndDep
                ? `Initial Payable Summary (Rent + Deposit): INR ${total.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
                : `Initial Payable Summary (Rent Only): INR ${total.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
        };

        const updateOnboardingMode = () => {
            const modeRadio = onboardForm.querySelector('input[name="onboardingModeChoice"]:checked');
            const isInvite = modeRadio && modeRadio.value === 'invite';

            onboardForm.action = isInvite ? '/ops/onboarding/invite' : '/ops/onboarding/manual';
            if (nameInput) nameInput.name = isInvite ? 'guestName' : 'fullName';
            if (manualSection) manualSection.classList.toggle('d-none', isInvite);
            if (selfSection) selfSection.classList.toggle('d-none', !isInvite);

            manualRequiredFields.forEach((el) => {
                el.required = !isInvite;
            });

            if (submitBtn) {
                submitBtn.innerHTML = isInvite
                    ? '<i class="bi bi-whatsapp me-1"></i>Reserve Bed &amp; Send WhatsApp Self-Onboarding Link'
                    : '<i class="bi bi-check2-circle me-1"></i>Activate Stay &amp; Generate Invoice';
                submitBtn.className = isInvite ? 'btn btn-success fw-semibold' : 'btn btn-primary fw-semibold';
            }
        };

        if (propSelect) propSelect.addEventListener('change', filterBedsByProperty);
        if (bedSelect) bedSelect.addEventListener('change', syncBedRent);
        if (rentInput) rentInput.addEventListener('input', updatePayableSummary);
        if (depositInput) depositInput.addEventListener('input', updatePayableSummary);
        onboardForm.querySelectorAll('input[name="initialPaymentOption"]').forEach((r) => {
            r.addEventListener('change', updatePayableSummary);
        });
        onboardForm.querySelectorAll('input[name="onboardingModeChoice"]').forEach((r) => {
            r.addEventListener('change', updateOnboardingMode);
        });

        filterBedsByProperty();
        updateOnboardingMode();
    }

    // Public Self-Onboarding ID Proof Image Reader
    const selfIdFile = document.getElementById('soIdFile');
    const selfIdBase64 = document.getElementById('selfOnboardIdBase64');
    if (selfIdFile && selfIdBase64) {
        selfIdFile.addEventListener('change', () => {
            const file = selfIdFile.files && selfIdFile.files[0];
            if (!file) {
                selfIdBase64.value = '';
                return;
            }
            const reader = new FileReader();
            reader.onload = () => {
                selfIdBase64.value = typeof reader.result === 'string' ? reader.result : '';
            };
            reader.readAsDataURL(file);
        });
    }
});
