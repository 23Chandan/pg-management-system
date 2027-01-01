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
    const formatDepositPolicyText = (ps) => {
        if (!ps) return '';
        const label = ps.depositRefundPolicy === 'NonRefundable'
            ? 'Non-Refundable'
            : (ps.depositRefundPolicy === 'PartiallyRefundable' ? 'Partially Refundable' : 'Refundable');
        return ps.depositPolicyNote ? `Policy (${label}): ${ps.depositPolicyNote}` : `Deposit Policy: ${label}`;
    };

    const applyPropertyPaymentSettingsToModal = (modalEl, propertyId, amount) => {
        if (!modalEl) return;
        const map = window.PGMS_PAYMENT_SETTINGS || {};
        const ps = propertyId ? map[String(propertyId)] || map[Number(propertyId)] || null : null;

        const policyWrap = modalEl.querySelector('#bookBedPolicyWrap');
        const policyText = modalEl.querySelector('#bookBedPolicyText');
        if (policyWrap && policyText) {
            const text = formatDepositPolicyText(ps);
            policyText.textContent = text;
            policyWrap.classList.toggle('d-none', !text);
        }

        const group = modalEl.querySelector('[data-payment-mode-group]');
        if (!group) return;

        const enabledMap = {
            Cashfree: ps ? Boolean(ps.enableCashfree) : true,
            DirectUpi: ps ? Boolean(ps.enableDirectUpi) : false,
            Cash: ps ? Boolean(ps.enableCash) : true
        };

        group.querySelectorAll('[data-mode-col]').forEach((col) => {
            const modeKey = col.getAttribute('data-mode-col');
            const isEnabled = enabledMap[modeKey] !== false;
            col.classList.toggle('d-none', !isEnabled);
            const radio = col.querySelector('[data-payment-mode-radio]');
            if (radio) radio.disabled = !isEnabled;
        });

        const radios = Array.from(group.querySelectorAll('[data-payment-mode-radio]'));
        const checkedEnabled = radios.find(r => r.checked && !r.disabled);
        if (!checkedEnabled) {
            const firstEnabled = radios.find(r => !r.disabled);
            if (firstEnabled) {
                firstEnabled.checked = true;
                firstEnabled.dispatchEvent(new Event('change'));
            }
        } else {
            checkedEnabled.dispatchEvent(new Event('change'));
        }

        const qrImg = group.querySelector('[data-upi-qr-img]');
        const upiIdEl = group.querySelector('[data-upi-id]');
        const upiMobEl = group.querySelector('[data-upi-mobile]');
        const bankEl = group.querySelector('[data-upi-bank-name]');
        const deepLinkEl = group.querySelector('[data-upi-deep-link]');
        const copyBtn = group.querySelector('[data-upi-copy-btn]');

        if (qrImg) {
            if (ps && ps.upiQrImageUrl) {
                qrImg.src = ps.upiQrImageUrl;
                qrImg.classList.remove('d-none');
            } else {
                qrImg.src = '';
                qrImg.classList.add('d-none');
            }
        }
        if (upiIdEl) upiIdEl.textContent = (ps && ps.upiId) ? ps.upiId : 'Not configured';
        if (upiMobEl) upiMobEl.textContent = (ps && ps.upiMobileNumber) ? ps.upiMobileNumber : '-';
        if (bankEl) bankEl.textContent = (ps && ps.bankAccountHolderName) ? ps.bankAccountHolderName : 'Not configured';
        if (copyBtn && ps && ps.upiId) {
            copyBtn.setAttribute('data-copy-text', ps.upiId);
        }
        if (deepLinkEl) {
            if (ps && ps.upiId) {
                const pn = encodeURIComponent(ps.bankAccountHolderName || ps.propertyName || 'PG Owner');
                const am = Number(amount || 0) > 0 ? `&am=${encodeURIComponent(Number(amount).toFixed(2))}` : '';
                deepLinkEl.href = `upi://pay?pa=${encodeURIComponent(ps.upiId)}&pn=${pn}${am}&cu=INR`;
                deepLinkEl.classList.remove('d-none');
            } else {
                deepLinkEl.href = '#';
                deepLinkEl.classList.add('d-none');
            }
        }
    };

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
            const tokenInput = bookModal.querySelector('[name="tokenAmount"]');
            let resolvedAmt = 2000;
            if (tokenInput) {
                const secDep = Number(btn.getAttribute('data-security-deposit') || 0);
                const baseRent = Number(btn.getAttribute('data-base-rent') || 0);
                resolvedAmt = secDep > 0 ? secDep : (baseRent > 0 ? baseRent : 2000);
                tokenInput.value = resolvedAmt;
            }
            const errEl = bookModal.querySelector('#bookBedDepositError');
            if (errEl) errEl.classList.add('d-none');
            applyPropertyPaymentSettingsToModal(bookModal, btn.getAttribute('data-property-id'), resolvedAmt);
        });

        const bookForm = bookModal.querySelector('form');
        if (bookForm) {
            bookForm.addEventListener('submit', (e) => {
                const tokenInput = bookForm.querySelector('[name="tokenAmount"]');
                const errEl = bookForm.querySelector('#bookBedDepositError');
                const val = Number(tokenInput ? tokenInput.value : 0);
                if (!Number.isFinite(val) || val <= 0) {
                    e.preventDefault();
                    if (errEl) errEl.classList.remove('d-none');
                    if (tokenInput) tokenInput.focus();
                } else if (errEl) {
                    errEl.classList.add('d-none');
                }
            });
        }
    }

    // WhatsApp Screenshot Verification Modal
    const verifyModal = document.getElementById('screenshotVerifyModal');
    if (verifyModal) {
        verifyModal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const id = btn.getAttribute('data-payment-id') || '0';
            const sourceType = btn.getAttribute('data-source-type') || 'OnboardingPayment';
            const propId = btn.getAttribute('data-property-id') || '';
            const guestName = btn.getAttribute('data-guest-name') || '-';
            const roomBed = btn.getAttribute('data-room-bed') || '-';
            const amount = btn.getAttribute('data-amount') || '0.00';
            const screenshotUrl = btn.getAttribute('data-screenshot-url') || '';
            const utr = btn.getAttribute('data-utr') || '';

            const imgEl = document.getElementById('verifyScreenshotImg');
            const emptyEl = document.getElementById('verifyScreenshotEmpty');
            if (imgEl && emptyEl) {
                imgEl.src = screenshotUrl;
                imgEl.classList.toggle('d-none', !screenshotUrl);
                emptyEl.classList.toggle('d-none', Boolean(screenshotUrl));
            }
            const gEl = document.getElementById('verifyGuestName');
            if (gEl) gEl.textContent = guestName;
            const rbEl = document.getElementById('verifyRoomBed');
            if (rbEl) rbEl.textContent = roomBed;
            const amtEl = document.getElementById('verifyExpectedAmount');
            if (amtEl) amtEl.textContent = `INR ${Number(amount).toLocaleString('en-IN', { minimumFractionDigits: 2 })}`;

            const psMap = window.PGMS_PAYMENT_SETTINGS || {};
            const ps = propId ? (psMap[String(propId)] || psMap[Number(propId)] || null) : null;
            const polEl = document.getElementById('verifyDepositPolicy');
            if (polEl) {
                polEl.textContent = ps ? formatDepositPolicyText(ps) : 'Refundable';
            }

            const vForm = document.getElementById('verifyScreenshotForm');
            const rForm = document.getElementById('rejectScreenshotForm');
            if (vForm) vForm.action = `/ops/payments/${encodeURIComponent(id)}/verify-screenshot`;
            if (rForm) rForm.action = `/ops/payments/${encodeURIComponent(id)}/reject-screenshot`;

            const vSrc = document.getElementById('verifySourceType');
            const rSrc = document.getElementById('rejectSourceType');
            if (vSrc) vSrc.value = sourceType;
            if (rSrc) rSrc.value = sourceType;

            const utrEl = document.getElementById('verifyUtrInput');
            if (utrEl) utrEl.value = utr;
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

    // Check-Out & Deposit Settlement Modal
    const checkOutModal = document.getElementById('checkOutModal');
    if (checkOutModal) {
        let heldDeposit = 0;
        const deductionInput = checkOutModal.querySelector('[name="damageDeductionAmount"]');
        const refundInput = checkOutModal.querySelector('[name="depositRefundedAmount"]');
        const appliedInput = checkOutModal.querySelector('[name="appliedDepositAmount"]');
        const refundFields = checkOutModal.querySelectorAll('.co-refund-only');
        const adjustFields = checkOutModal.querySelectorAll('.co-adjust-only');
        const submitBtn = checkOutModal.querySelector('[data-co-submit-btn]');
        const modeRadios = checkOutModal.querySelectorAll('input[name="settlementMode"]');

        const syncSettlementMode = () => {
            const selected = checkOutModal.querySelector('input[name="settlementMode"]:checked');
            const mode = selected ? selected.value : 'RefundAndCheckOut';
            const isRefund = mode === 'RefundAndCheckOut';
            refundFields.forEach(el => el.classList.toggle('d-none', !isRefund));
            adjustFields.forEach(el => el.classList.toggle('d-none', isRefund));
            if (submitBtn) {
                submitBtn.textContent = isRefund ? 'Confirm Check-Out' : 'Apply Deposit Adjustment';
                submitBtn.classList.toggle('btn-danger', isRefund);
                submitBtn.classList.toggle('btn-primary', !isRefund);
            }
        };

        modeRadios.forEach(r => r.addEventListener('change', syncSettlementMode));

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
            const policyRaw = btn.getAttribute('data-deposit-policy') || 'Refundable';
            const policyNote = btn.getAttribute('data-deposit-policy-note') || '';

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
            const policyEl = checkOutModal.querySelector('[data-deposit-policy-badge]');
            if (policyEl) {
                const isNonRef = policyRaw === 'NonRefundable';
                const isPartial = policyRaw === 'PartiallyRefundable';
                const label = isNonRef ? 'Non-Refundable' : (isPartial ? 'Partially Refundable' : 'Refundable');
                policyEl.className = `badge ${isNonRef ? 'bg-warning-subtle text-warning-emphasis border border-warning-subtle' : 'bg-success-subtle text-success border border-success-subtle'}`;
                policyEl.textContent = policyNote ? `Policy: ${label} · ${policyNote}` : `Policy: ${label}`;
            }

            if (deductionInput) deductionInput.value = '0';
            if (refundInput) refundInput.value = heldDeposit.toFixed(2);
            if (appliedInput) appliedInput.value = heldDeposit.toFixed(2);

            const defaultMode = (policyRaw === 'NonRefundable' && heldDeposit > 0)
                ? 'AdjustNextMonthBill'
                : 'RefundAndCheckOut';
            const targetRadio = checkOutModal.querySelector(`input[name="settlementMode"][value="${defaultMode}"]`);
            if (targetRadio) targetRadio.checked = true;
            syncSettlementMode();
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
                    headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
                    body: JSON.stringify(payload)
                });
                if (resp.status === 401) {
                    window.location.href = '/login?msg=session_expired';
                    return;
                }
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
                    headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' }
                });
                if (resp.status === 401) {
                    window.location.href = '/login?msg=session_expired';
                    return;
                }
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
                    headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' }
                });
                if (resp.status === 401) {
                    window.location.href = '/login?msg=session_expired';
                    return;
                }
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
    const staffMobileCards = document.querySelectorAll('.pgms-mobile-summary-card.staff-row');
    const staffVisibleCount = document.getElementById('staffVisibleCount');
    const staffFilterEmptyRow = document.getElementById('staffFilterEmptyRow');

    if (staffRows.length > 0 || staffMobileCards.length > 0) {
        const matchesFilter = (el, query, propId, role, status) => {
            const matchSearch = !query || (el.getAttribute('data-search') || '').includes(query);
            const matchProp = !propId || el.getAttribute('data-property-id') === propId;
            const matchRole = !role || el.getAttribute('data-role') === role;
            const matchStatus = !status || el.getAttribute('data-status') === status;
            return matchSearch && matchProp && matchRole && matchStatus;
        };
        const applyStaffFilters = () => {
            const query = (staffSearchInput?.value || '').trim().toLowerCase();
            const propId = staffPropertyFilter?.value || '';
            const role = staffRoleFilter?.value || '';
            const status = staffStatusFilter?.value || '';

            let visible = 0;
            staffRows.forEach((row) => {
                const show = matchesFilter(row, query, propId, role, status);
                row.classList.toggle('d-none', !show);
                if (show) visible += 1;
            });
            staffMobileCards.forEach((card) => {
                const show = matchesFilter(card, query, propId, role, status);
                card.classList.toggle('d-none', !show);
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

    // Payment Mode Step (Cashfree vs Direct UPI vs Cash)
    document.querySelectorAll('[data-payment-mode-group]').forEach((group) => {
        const cashBox = group.querySelector('[data-cash-received-box]');
        const onlineBox = group.querySelector('[data-online-info-box]');
        const directUpiBox = group.querySelector('[data-direct-upi-box]');
        const methodInput = group.querySelector('[data-payment-method-input]');
        const radios = group.querySelectorAll('[data-payment-mode-radio]');

        const syncMode = () => {
            const checkedRadio = Array.from(radios).find(r => r.checked);
            const selected = checkedRadio?.value || 'Cash';
            const isOnline = selected === 'Online';
            const isDirectUpi = selected === 'DirectUpi';
            if (cashBox) cashBox.classList.toggle('d-none', isOnline || isDirectUpi);
            if (onlineBox) onlineBox.classList.toggle('d-none', !isOnline);
            if (directUpiBox) directUpiBox.classList.toggle('d-none', !isDirectUpi);
            if (methodInput) {
                methodInput.value = checkedRadio?.getAttribute('data-method-name') || (isOnline ? 'Cashfree' : (isDirectUpi ? 'DirectUpi' : 'Cash'));
            }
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

    document.querySelectorAll('[data-copy-relative-url]').forEach((btn) => {
        btn.addEventListener('click', () => {
            const rel = btn.getAttribute('data-copy-relative-url') || '';
            const fullUrl = rel.startsWith('http') ? rel : `${window.location.origin}${rel}`;
            copyTextWithFeedback(btn, fullUrl);
        });
    });

    document.querySelectorAll('[data-cashfree-demo-pay-btn]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const endpoint = btn.getAttribute('data-order-endpoint');
            let sessionId = (btn.getAttribute('data-cashfree-session-id') || '').trim();
            let envMode = (btn.getAttribute('data-cashfree-env') || 'sandbox').trim().toLowerCase();
            if (envMode !== 'production') envMode = 'sandbox';

            const origHtml = btn.innerHTML;
            btn.disabled = true;
            btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Opening Cashfree...';

            try {
                if (!sessionId && endpoint) {
                    const resp = await fetch(endpoint, {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' }
                    });
                    if (resp.status === 401) {
                        window.location.href = '/login?msg=session_expired';
                        return;
                    }
                    const data = await resp.json();
                    if (!resp.ok) {
                        alert(data.message || 'Could not initiate Cashfree Sandbox order.');
                        return;
                    }
                    sessionId = data.paymentSessionId || '';
                    if (data.environment) {
                        envMode = data.environment.toLowerCase() === 'production' ? 'production' : 'sandbox';
                    }
                    if (sessionId) {
                        btn.setAttribute('data-cashfree-session-id', sessionId);
                    }
                }

                if (!sessionId) {
                    alert('Cashfree payment session is unavailable. Please verify Cashfree credentials.');
                    return;
                }

                if (typeof window.Cashfree !== 'function') {
                    alert('Cashfree JS SDK failed to load. Check internet connectivity and retry.');
                    return;
                }

                const cashfree = window.Cashfree({ mode: envMode });
                await cashfree.checkout({
                    paymentSessionId: sessionId,
                    redirectTarget: '_self'
                });
            } catch {
                alert('Network error initiating Cashfree Sandbox Checkout.');
            } finally {
                btn.disabled = false;
                btn.innerHTML = origHtml;
            }
        });
    });

    function showToast(message, variant = 'success') {
        let container = document.getElementById('pgmsToastContainer');
        if (!container) {
            container = document.createElement('div');
            container.id = 'pgmsToastContainer';
            container.className = 'toast-container position-fixed top-0 end-0 p-3';
            container.style.zIndex = '1090';
            document.body.appendChild(container);
        }

        const bgClass = variant === 'danger'
            ? 'text-bg-danger'
            : variant === 'warning'
                ? 'text-bg-warning'
                : 'text-bg-success';

        const toastEl = document.createElement('div');
        toastEl.className = `toast align-items-center ${bgClass} border-0 shadow`;
        toastEl.setAttribute('role', 'alert');
        toastEl.setAttribute('aria-live', 'assertive');
        toastEl.setAttribute('aria-atomic', 'true');
        toastEl.innerHTML = `
            <div class="d-flex">
                <div class="toast-body small fw-semibold"></div>
                <button type="button" class="btn-close ${variant === 'warning' ? '' : 'btn-close-white'} me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button>
            </div>
        `;
        toastEl.querySelector('.toast-body').textContent = message;
        container.appendChild(toastEl);

        if (window.bootstrap && window.bootstrap.Toast) {
            const toast = new window.bootstrap.Toast(toastEl, { delay: 5000 });
            toastEl.addEventListener('hidden.bs.toast', () => toastEl.remove());
            toast.show();
        } else {
            setTimeout(() => toastEl.remove(), 5000);
        }
    }

    function updateInvoiceRemindedBadges(invoiceId, isoTimestamp) {
        if (!invoiceId || !isoTimestamp) return;
        const formatted = new Date(isoTimestamp).toLocaleString('en-IN');
        document.querySelectorAll(`[data-invoice-reminded-label="${invoiceId}"]`).forEach((el) => {
            el.classList.remove('d-none', 'text-muted');
            el.classList.add('text-success');
            el.textContent = `Reminded ${formatted}`;
        });
    }

    document.querySelectorAll('[data-send-wa-reminder-btn]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const endpoint = btn.getAttribute('data-endpoint');
            const invoiceId = btn.getAttribute('data-invoice-id');
            const waPhone = btn.getAttribute('data-wa-phone');
            const waTextPrefix = btn.getAttribute('data-wa-text-prefix');
            const payPath = btn.getAttribute('data-pay-path');
            const markRemindedEndpoint = btn.getAttribute('data-mark-reminded-endpoint');

            // One-click wa.me flow + DB timestamp mark-reminded
            if (waPhone && waTextPrefix && markRemindedEndpoint) {
                const payUrl = payPath ? `${window.location.origin}${payPath}` : window.location.origin;
                const fullMsg = `${waTextPrefix}${payUrl}`;
                const waUrl = `https://wa.me/${waPhone}?text=${encodeURIComponent(fullMsg)}`;
                window.open(waUrl, '_blank', 'noopener,noreferrer');

                const origHtml = btn.innerHTML;
                btn.disabled = true;
                try {
                    const resp = await fetch(markRemindedEndpoint, {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' }
                    });
                    if (resp.status === 401) {
                        window.location.href = '/login?msg=session_expired';
                        return;
                    }
                    const data = await resp.json();
                    if (resp.ok) {
                        updateInvoiceRemindedBadges(invoiceId, data.lastReminderSentAt || new Date().toISOString());
                        showToast(`WhatsApp reminder opened for ${waPhone}.`, 'success');
                    } else {
                        showToast(data.message || 'WhatsApp opened, but failed to log reminder timestamp.', 'warning');
                    }
                } catch {
                    showToast('WhatsApp opened, but network error logged reminder timestamp.', 'warning');
                } finally {
                    btn.disabled = false;
                    btn.innerHTML = origHtml;
                }
                return;
            }

            if (!endpoint) return;

            const origHtml = btn.innerHTML;
            btn.disabled = true;
            btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Sending...';

            try {
                const resp = await fetch(endpoint, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' }
                });
                if (resp.status === 401) {
                    window.location.href = '/login?msg=session_expired';
                    return;
                }
                const data = await resp.json();
                if (!resp.ok) {
                    showToast(data.message || 'Failed to send WhatsApp rent reminder.', 'danger');
                    return;
                }
                if (data.provider === 'WaLink' && data.whatsappShareUrl) {
                    window.open(data.whatsappShareUrl, '_blank', 'noopener,noreferrer');
                    showToast(`WhatsApp share link opened for ${data.normalizedPhone || 'guest'}.`, 'success');
                } else if (data.success) {
                    const modeNote = data.simulated ? 'Simulated' : (data.externalId || 'Sent');
                    showToast(`WhatsApp rent reminder sent to ${data.normalizedPhone || 'guest'} (${modeNote}).`, 'success');
                    updateInvoiceRemindedBadges(invoiceId, data.lastReminderSentAt || new Date().toISOString());
                } else {
                    showToast(data.errorMessage || 'WhatsApp reminder failed.', 'danger');
                }
            } catch {
                showToast('Network error sending WhatsApp rent reminder.', 'danger');
            } finally {
                btn.disabled = false;
                btn.innerHTML = origHtml;
            }
        });
    });

    document.querySelectorAll('[data-send-bulk-wa-reminders-btn], #confirmSendOverdueRemindersBtn').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const endpoint = btn.getAttribute('data-endpoint');
            const propertyId = btn.getAttribute('data-property-id');
            const isOverdueConfirm = btn.id === 'confirmSendOverdueRemindersBtn';
            const overdueOnly = isOverdueConfirm || btn.getAttribute('data-overdue-only') === 'true';
            const applyLateFee = isOverdueConfirm
                ? (document.querySelector('input[name="overdueApplyLateFee"]:checked')?.value === 'true')
                : false;
            if (!endpoint) return;

            const origHtml = btn.innerHTML;
            btn.disabled = true;
            btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Sending Reminders...';

            try {
                const resp = await fetch(endpoint, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
                    body: JSON.stringify({ propertyId: propertyId ? Number(propertyId) : null, overdueOnly, applyLateFee })
                });
                if (resp.status === 401) {
                    window.location.href = '/login?msg=session_expired';
                    return;
                }
                const data = await resp.json();
                if (!resp.ok) {
                    showToast(data.message || 'Failed to run bulk WhatsApp reminders.', 'danger');
                    return;
                }
                if (Array.isArray(data.results)) {
                    data.results.forEach((item) => {
                        if (item.success && item.lastReminderSentAt) {
                            updateInvoiceRemindedBadges(item.invoiceId, item.lastReminderSentAt);
                        }
                    });
                }
                const variant = data.failedCount > 0 && data.sentCount === 0
                    ? 'danger'
                    : data.failedCount > 0
                        ? 'warning'
                        : 'success';
                showToast(
                    overdueOnly
                        ? `Overdue reminders: ${data.sentCount} sent, ${data.failedCount} failed (${data.totalUnpaid} overdue).`
                        : `Rent reminders: ${data.sentCount} sent, ${data.failedCount} failed (${data.totalUnpaid} unpaid).`,
                    variant
                );
                if (isOverdueConfirm) {
                    const modalEl = document.getElementById('overdueReminderConfirmModal');
                    if (modalEl && window.bootstrap) {
                        window.bootstrap.Modal.getOrCreateInstance(modalEl).hide();
                    }
                    if (applyLateFee) {
                        setTimeout(() => window.location.reload(), 650);
                    }
                }
            } catch {
                showToast('Network error sending bulk WhatsApp reminders.', 'danger');
            } finally {
                btn.disabled = false;
                btn.innerHTML = origHtml;
            }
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
                        headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' }
                    });
                    if (resp.status === 401) {
                        window.location.href = '/login?msg=session_expired';
                        return;
                    }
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

    // Owner Revenue vs Expense Chart.js (Theme-Aware)
    const ownerChartCanvas = document.getElementById('ownerRevenueExpenseChart');
    if (ownerChartCanvas && window.Chart) {
        try {
            const labels = JSON.parse(ownerChartCanvas.getAttribute('data-labels') || '[]');
            const revenue = JSON.parse(ownerChartCanvas.getAttribute('data-revenue') || '[]');
            const expenses = JSON.parse(ownerChartCanvas.getAttribute('data-expenses') || '[]');
            const getChartColors = () => {
                const isDark = document.documentElement.getAttribute('data-theme') === 'dark';
                return {
                    text: isDark ? '#94A3B8' : '#475569',
                    grid: isDark ? '#1F2937' : '#E2E8F0'
                };
            };
            const initialColors = getChartColors();
            const ownerChart = new window.Chart(ownerChartCanvas, {
                type: 'bar',
                data: {
                    labels,
                    datasets: [
                        {
                            label: 'Revenue (INR)',
                            data: revenue,
                            backgroundColor: '#6366F1',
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
                        legend: {
                            position: 'bottom',
                            labels: { color: initialColors.text }
                        }
                    },
                    scales: {
                        y: {
                            beginAtZero: true,
                            ticks: { color: initialColors.text },
                            grid: { color: initialColors.grid }
                        },
                        x: {
                            ticks: { color: initialColors.text },
                            grid: { display: false }
                        }
                    }
                }
            });

            window.addEventListener('pgms:themechange', () => {
                const c = getChartColors();
                ownerChart.options.plugins.legend.labels.color = c.text;
                ownerChart.options.scales.y.ticks.color = c.text;
                ownerChart.options.scales.y.grid.color = c.grid;
                ownerChart.options.scales.x.ticks.color = c.text;
                ownerChart.update();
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

    // Instant Guest & Bed Detail Slide-Over Drawer (Bottom Sheet on Mobile)
    const bedDrawerEl = document.getElementById('bedDetailDrawer');
    if (bedDrawerEl && window.bootstrap) {
        const bedDrawer = bootstrap.Offcanvas.getOrCreateInstance(bedDrawerEl);
        let drawerCtx = { returnTo: '/', guests: [], openInvoices: [] };
        const ctxEl = document.getElementById('pgmsGuestDrawerContext');
        if (ctxEl) {
            try {
                drawerCtx = JSON.parse(ctxEl.textContent || '{}') || drawerCtx;
            } catch {
                // ignore malformed json
            }
        }
        const guestsById = new Map((drawerCtx.guests || []).map(g => [String(g.id), g]));
        const guestsByStayId = new Map(
            (drawerCtx.guests || [])
                .filter(g => g.activeStay && g.activeStay.id)
                .map(g => [String(g.activeStay.id), g])
        );
        const openInvoicesByStayId = new Map();
        (drawerCtx.openInvoices || []).forEach((inv) => {
            const key = String(inv.stayId);
            if (!openInvoicesByStayId.has(key)) openInvoicesByStayId.set(key, []);
            openInvoicesByStayId.get(key).push(inv);
        });

        const escapeDrawerHtml = (val) => String(val ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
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
            Object.entries(attrs).forEach(([k, v]) => b.setAttribute(k, v));
            b.addEventListener('click', () => {
                const targetEl = document.querySelector(modalSelector);
                if (!targetEl || !window.bootstrap) return;
                const openModal = () => {
                    window.bootstrap.Modal.getOrCreateInstance(targetEl).show(b);
                };
                if (bedDrawerEl && bedDrawerEl.classList.contains('show')) {
                    bedDrawerEl.addEventListener('hidden.bs.offcanvas', openModal, { once: true });
                    bedDrawer.hide();
                } else {
                    openModal();
                }
            });
            return b;
        };
        const makeNavActionButton = (href, btnClass, btnText) => {
            const a = document.createElement('a');
            a.href = href;
            a.className = btnClass;
            a.textContent = btnText;
            a.addEventListener('click', () => {
                if (bedDrawerEl && bedDrawerEl.classList.contains('show')) {
                    bedDrawer.hide();
                }
            });
            return a;
        };
        const makeWhatsAppAction = (phone, message, label) => {
            const url = window.buildWhatsAppLink(phone, message);
            if (!url) return null;
            const a = document.createElement('a');
            a.href = url;
            a.target = '_blank';
            a.rel = 'noopener noreferrer';
            a.className = 'btn btn-success fw-semibold w-100';
            a.innerHTML = `<i class="bi bi-whatsapp me-2"></i>${label || 'Send WhatsApp Link'}`;
            return a;
        };
        const renderKycPanel = (guestRecord, stayObj) => {
            const kycBadge = document.getElementById('drawerKycBadge');
            const kycBox = document.getElementById('drawerKycDetails');
            if (!kycBox || !kycBadge) return;

            kycBox.innerHTML = '';
            const hasId = Boolean(stayObj && (stayObj.idProofLast4 || stayObj.idProofNumber || stayObj.idProofFileKey || stayObj.idProofUrl || stayObj.hasAadhaarFront || stayObj.hasAadhaarBack));
            kycBadge.classList.remove('d-none', 'pill-Available', 'pill-Reserved');
            kycBadge.classList.add(hasId ? 'pill-Available' : 'pill-Reserved');
            kycBadge.textContent = hasId ? 'KYC On File' : 'KYC Pending';

            const lines = [];
            if (guestRecord?.dateOfBirth) lines.push(`<div><span class="text-muted">DOB:</span> <strong>${escapeDrawerHtml(guestRecord.dateOfBirth)}</strong></div>`);
            if (stayObj) {
                if (stayObj.gender) lines.push(`<div><span class="text-muted">Gender:</span> <strong>${escapeDrawerHtml(stayObj.gender)}</strong></div>`);
                if (stayObj.occupationOrCollege) lines.push(`<div><span class="text-muted">Work / College:</span> <strong>${escapeDrawerHtml(stayObj.occupationOrCollege)}</strong></div>`);
                if (stayObj.permanentAddress) lines.push(`<div><span class="text-muted">Address:</span> <strong>${escapeDrawerHtml(stayObj.permanentAddress)}</strong></div>`);
                const maskedId = stayObj.idProofLast4
                    ? `XXXX-${stayObj.idProofLast4}`
                    : (stayObj.idProofNumber || 'Not recorded');
                const idText = [stayObj.idProofType || 'ID', maskedId].join(': ');
                lines.push(`<div><span class="text-muted">ID Proof:</span> <strong>${escapeDrawerHtml(idText)}</strong></div>`);
                if (stayObj.emergencyContactName || stayObj.emergencyContactPhone) {
                    const emPhone = stayObj.emergencyContactPhone ? ` (${escapeDrawerHtml(stayObj.emergencyContactPhone)})` : '';
                    lines.push(`<div><span class="text-muted">Emergency:</span> <strong>${escapeDrawerHtml(stayObj.emergencyContactName || 'Contact')}${emPhone}</strong></div>`);
                }
                if (stayObj.expectedCheckoutDate) {
                    lines.push(`<div><span class="text-muted">Checkout Notice:</span> <strong class="text-warning-emphasis">${escapeDrawerHtml(stayObj.expectedCheckoutDate)}</strong></div>`);
                }
                const viewHref = stayObj.idProofFileKey
                    ? `/ops/stays/${encodeURIComponent(stayObj.id)}/id-proof`
                    : stayObj.idProofUrl;
                if (viewHref) {
                    lines.push(`<div class="mt-1"><a href="${escapeDrawerHtml(viewHref)}" target="_blank" rel="noopener noreferrer" class="btn btn-outline-primary btn-sm"><i class="bi bi-file-earmark-lock2 me-1"></i>View ID Document</a></div>`);
                }
                if (stayObj.hasAadhaarFront || stayObj.hasAadhaarBack) {
                    const aadhaarBtns = [];
                    if (stayObj.hasAadhaarFront) {
                        aadhaarBtns.push(`<a href="/api/guests/stays/${encodeURIComponent(stayObj.id)}/aadhaar/front" target="_blank" rel="noopener noreferrer" class="btn btn-outline-primary btn-sm"><i class="bi bi-card-image me-1"></i>Aadhaar Front</a>`);
                    }
                    if (stayObj.hasAadhaarBack) {
                        aadhaarBtns.push(`<a href="/api/guests/stays/${encodeURIComponent(stayObj.id)}/aadhaar/back" target="_blank" rel="noopener noreferrer" class="btn btn-outline-primary btn-sm"><i class="bi bi-card-image me-1"></i>Aadhaar Back</a>`);
                    }
                    lines.push(`<div class="d-flex flex-wrap gap-2 mt-2">${aadhaarBtns.join('')}</div>`);
                }
            }
            if (lines.length > 0) {
                kycBox.innerHTML = lines.join('');
                kycBox.classList.remove('d-none');
            } else {
                kycBox.classList.add('d-none');
            }
        };

        const populateOccupiedGuestActions = (actionsPanel, stayId, guestId, guestName, guestPhone, bedLabel, deposit, propertyName, returnTo) => {
            if (!actionsPanel) return;
            const guestRecord = guestsByStayId.get(String(stayId));
            const stayObj = guestRecord?.activeStay || null;

            if (stayId) {
                actionsPanel.appendChild(makeModalButton('#checkOutModal', {
                    'data-stay-id': stayId,
                    'data-guest-name': guestName,
                    'data-bed-label': bedLabel,
                    'data-deposit-paid': deposit,
                    'data-deposit-policy': stayObj?.depositRefundPolicy || 'Refundable',
                    'data-deposit-policy-note': stayObj?.depositPolicyNote || ''
                }, 'btn btn-outline-danger w-100', 'Check-Out & Deposit Settlement'));
            }
        };

        const openBedDrawer = (tile) => {
            const propertyId = tile.getAttribute('data-property-id') || '';
            const roomId = tile.getAttribute('data-room-id') || '';
            const bedId = tile.getAttribute('data-bed-id') || '';
            const bedLabel = tile.getAttribute('data-bed-label') || '';
            const status = tile.getAttribute('data-bed-status') || 'Vacant';
            const roomNumber = tile.getAttribute('data-room-number') || '';
            const propertyName = tile.getAttribute('data-property-name') || '';
            const sharing = tile.getAttribute('data-sharing-type') || '';
            const baseRent = tile.getAttribute('data-base-rent') || '0';
            const depositRaw = tile.getAttribute('data-security-deposit') || '';
            const deposit = depositRaw !== '' ? depositRaw : '0';
            const isAc = tile.getAttribute('data-is-ac') === 'true';
            const hasAttachedBath = tile.getAttribute('data-attached-bath') === 'true';
            const returnTo = tile.getAttribute('data-return-to') || drawerCtx.returnTo || '/';

            const statusPill = document.getElementById('drawerBedStatusPill');
            if (statusPill) {
                statusPill.className = `status-pill pill-${status} mb-1`;
                statusPill.textContent = status;
            }
            const facTags = [sharing, isAc ? 'AC' : 'Non-AC', hasAttachedBath ? 'Attached Bath' : 'Common Bath'].filter(Boolean).join(' · ');
            setDrawerText('bedDetailDrawerLabel', `Bed ${bedLabel}`);
            const cleanRoomNum = String(roomNumber || '').replace(/^room\s+/i, '');
            setDrawerText('drawerBedSub', `${propertyName} · Room ${cleanRoomNum}`);
            setDrawerText('drawerSharing', facTags);
            setDrawerText('drawerRent', `INR ${Number(baseRent).toLocaleString('en-IN')}`);
            setDrawerText('drawerDeposit', depositRaw !== '' ? `INR ${Number(depositRaw).toLocaleString('en-IN')}` : 'Set per guest');
            setDrawerText('drawerBalanceDue', '-');
            setDrawerText('drawerProperty', propertyName);

            const occPanel = document.getElementById('drawerOccupantPanel');
            const kycBadge = document.getElementById('drawerKycBadge');
            const kycBox = document.getElementById('drawerKycDetails');
            const actionsPanel = document.getElementById('drawerActionsPanel');
            if (actionsPanel) actionsPanel.innerHTML = '';
            if (kycBadge) kycBadge.classList.add('d-none');
            if (kycBox) kycBox.classList.add('d-none');

            if (status === 'Occupied') {
                const stayId = tile.getAttribute('data-stay-id') || '';
                const guestName = tile.getAttribute('data-guest-name') || '';
                const guestPhone = tile.getAttribute('data-guest-phone') || '';
                const checkInDate = tile.getAttribute('data-checkin-date') || '';
                const agreedRent = tile.getAttribute('data-agreed-rent') || baseRent;

                const guestRecord = guestsByStayId.get(String(stayId));
                const stayObj = guestRecord?.activeStay || null;
                const resolvedDeposit = stayObj ? stayObj.depositPaid : deposit;
                const stayInvoices = openInvoicesByStayId.get(String(stayId)) || [];
                const totalOpenDue = stayInvoices.reduce((sum, i) => sum + Number(i.balanceDue || 0), 0);

                setDrawerText('drawerRent', `INR ${Number(agreedRent).toLocaleString('en-IN')}`);
                setDrawerText('drawerDeposit', `INR ${Number(resolvedDeposit).toLocaleString('en-IN')}`);
                const balEl = document.getElementById('drawerBalanceDue');
                if (balEl) {
                    balEl.textContent = totalOpenDue > 0 ? `INR ${totalOpenDue.toLocaleString('en-IN', { minimumFractionDigits: 2 })}` : 'Settled (INR 0)';
                    balEl.className = totalOpenDue > 0 ? 'text-danger' : 'text-success';
                }

                if (occPanel) occPanel.classList.remove('d-none');
                setDrawerText('drawerOccupantHeading', 'Active Tenant & KYC');
                setDrawerText('drawerPersonName', guestName);
                setDrawerText('drawerPersonPhone', guestPhone);
                setDrawerText('drawerPersonMeta', `Checked in: ${checkInDate} · Rent: INR ${Number(agreedRent).toLocaleString('en-IN')}/mo`);
                renderKycPanel(guestRecord, stayObj);

                populateOccupiedGuestActions(actionsPanel, stayId, guestRecord?.id || '', guestName, guestPhone, bedLabel, resolvedDeposit, propertyName, returnTo);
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
                        const waBtn = makeWhatsAppAction(bPhone, `Hi ${bGuest}, your advance booking for ${propertyName} (Bed ${bedLabel}) is confirmed for ${bDate}.`, 'Send WhatsApp Link');
                        if (waBtn) actionsPanel.appendChild(waBtn);
                        const completeHref = `${drawerCtx.basePath || '/owner'}?tab=onboarding&propertyId=${encodeURIComponent(propertyId)}&roomId=${encodeURIComponent(roomId)}&bedId=${encodeURIComponent(bedId)}&bookingId=${encodeURIComponent(bookingId)}&guestName=${encodeURIComponent(bGuest)}&whatsAppNumber=${encodeURIComponent(bPhone)}&checkInDate=${encodeURIComponent(bDate)}&paidDeposit=${encodeURIComponent(bToken)}&mode=walkin`;
                        actionsPanel.appendChild(makeNavActionButton(completeHref, 'btn btn-primary w-100 fw-semibold', 'Complete Check-In'));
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
                        const waBtn = makeWhatsAppAction(iPhone, inviteMsg, 'Send on WhatsApp');
                        if (waBtn) actionsPanel.appendChild(waBtn);
                        const openLink = document.createElement('a');
                        openLink.href = `/onboard/${encodeURIComponent(iToken)}`;
                        openLink.target = '_blank';
                        openLink.className = 'btn btn-outline-primary w-100';
                        openLink.textContent = 'Open Self-Onboarding Link';
                        actionsPanel.appendChild(openLink);
                        actionsPanel.appendChild(makePostForm(`/ops/onboarding/${inviteId}/cancel`, { returnTo }, 'btn btn-outline-danger w-100', 'Cancel Invite & Release Bed'));
                    }
                }
            } else if (status === 'Vacant' || status === 'Available') {
                if (occPanel) occPanel.classList.add('d-none');
                if (actionsPanel) {
                    const walkInHref = `${drawerCtx.basePath || '/owner'}?tab=onboarding&propertyId=${encodeURIComponent(propertyId)}&roomId=${encodeURIComponent(roomId)}&bedId=${encodeURIComponent(bedId)}&mode=walkin`;
                    actionsPanel.appendChild(makeNavActionButton(walkInHref, 'btn btn-primary w-100 fw-semibold', 'Direct Walk-In Check-In'));
                    actionsPanel.appendChild(makeModalButton('#bookBedModal', {
                        'data-property-id': propertyId,
                        'data-bed-id': bedId,
                        'data-bed-label': bedLabel,
                        'data-base-rent': baseRent,
                        'data-security-deposit': deposit
                    }, 'btn btn-warning w-100 fw-semibold', 'Reserve Bed (Advance Booking)'));
                    actionsPanel.appendChild(makePostForm(`/ops/beds/${bedId}/status`, { returnTo, status: 'Maintenance' }, 'btn btn-outline-secondary w-100', 'Mark Under Maintenance'));
                }
            } else {
                if (occPanel) occPanel.classList.add('d-none');
                if (actionsPanel) {
                    actionsPanel.appendChild(makePostForm(`/ops/beds/${bedId}/status`, { returnTo, status: 'Vacant' }, 'btn btn-success w-100', 'Mark Bed Vacant'));
                }
            }

            bedDrawer.show();
        };

        const openGuestDrawer = (trigger) => {
            const guestId = trigger.getAttribute('data-guest-id') || '';
            const guestRecord = guestsById.get(String(guestId));
            if (!guestRecord) return;

            const stay = guestRecord.activeStay;
            const status = stay ? (stay.stayStatus || 'Active') : 'Unassigned';
            const statusPill = document.getElementById('drawerBedStatusPill');
            if (statusPill) {
                statusPill.className = `status-pill ${stay ? 'pill-Occupied' : 'pill-Maintenance'} mb-1`;
                statusPill.textContent = status;
            }

            setDrawerText('bedDetailDrawerLabel', guestRecord.fullName);
            const cleanStayRoom = stay ? String(stay.roomNumber || '').replace(/^room\s+/i, '') : '';
            setDrawerText('drawerBedSub', stay ? `${stay.propertyName} · Room ${cleanStayRoom} · ${stay.bedLabel}` : 'Unassigned Guest Account');

            if (stay) {
                const facTags = [`Room ${cleanStayRoom}`, stay.isAc ? 'AC' : 'Non-AC', stay.hasAttachedBathroom ? 'Attached Bath' : 'Common Bath'].join(' · ');
                setDrawerText('drawerSharing', facTags);
                setDrawerText('drawerRent', `INR ${Number(stay.agreedMonthlyRent).toLocaleString('en-IN')}`);
                setDrawerText('drawerDeposit', `INR ${Number(stay.depositPaid).toLocaleString('en-IN')}`);
                setDrawerText('drawerProperty', stay.propertyName);

                const stayInvoices = openInvoicesByStayId.get(String(stay.id)) || [];
                const totalOpenDue = stayInvoices.reduce((sum, i) => sum + Number(i.balanceDue || 0), 0);
                const balEl = document.getElementById('drawerBalanceDue');
                if (balEl) {
                    balEl.textContent = totalOpenDue > 0 ? `INR ${totalOpenDue.toLocaleString('en-IN', { minimumFractionDigits: 2 })}` : 'Settled (INR 0)';
                    balEl.className = totalOpenDue > 0 ? 'text-danger' : 'text-success';
                }
            } else {
                setDrawerText('drawerSharing', 'Not checked in');
                setDrawerText('drawerRent', '-');
                setDrawerText('drawerDeposit', '-');
                setDrawerText('drawerBalanceDue', '-');
                setDrawerText('drawerProperty', '-');
            }

            const occPanel = document.getElementById('drawerOccupantPanel');
            if (occPanel) occPanel.classList.remove('d-none');
            setDrawerText('drawerOccupantHeading', 'Guest Profile & KYC');
            setDrawerText('drawerPersonName', guestRecord.fullName);
            setDrawerText('drawerPersonPhone', guestRecord.phone);
            setDrawerText('drawerPersonMeta', stay ? `Checked in: ${stay.checkInDate}` : 'Account ready for bed check-in');
            renderKycPanel(guestRecord, stay);

            const actionsPanel = document.getElementById('drawerActionsPanel');
            if (actionsPanel) {
                actionsPanel.innerHTML = '';
                if (stay) {
                    populateOccupiedGuestActions(actionsPanel, stay.id, guestRecord.id, guestRecord.fullName, guestRecord.phone, stay.bedLabel, stay.depositPaid, stay.propertyName, drawerCtx.returnTo || '/');
                } else {
                    const profileBtn = makeProfileLink(guestRecord.id);
                    if (profileBtn) actionsPanel.appendChild(profileBtn);
                    const waBtn = makeWhatsAppAction(guestRecord.phone, `Hi ${guestRecord.fullName}, your PGMS account is ready. Please reach out to complete your bed check-in.`, 'Send WhatsApp Link');
                    if (waBtn) actionsPanel.appendChild(waBtn);
                }
            }

            bedDrawer.show();
        };

        const urlGuestId = new URLSearchParams(window.location.search).get('guestId');
        if (urlGuestId && guestsById.has(String(urlGuestId))) {
            const synthetic = document.createElement('div');
            synthetic.setAttribute('data-guest-id', String(urlGuestId));
            openGuestDrawer(synthetic);
        }

        document.querySelectorAll('[data-bed-drawer-trigger]').forEach((tile) => {
            tile.addEventListener('click', () => openBedDrawer(tile));
            tile.addEventListener('keydown', (e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                    e.preventDefault();
                    openBedDrawer(tile);
                }
            });
        });

        document.querySelectorAll('[data-guest-drawer-trigger]').forEach((el) => {
            el.addEventListener('click', (e) => {
                if (e.target.closest('button, a, form, input, select')) return;
                openGuestDrawer(el);
            });
        });

        document.querySelectorAll('[data-guest-drawer-btn]').forEach((btn) => {
            btn.addEventListener('click', (e) => {
                e.stopPropagation();
                openGuestDrawer(btn);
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

    // Guest Profile ID Proof Image Reader (Owner Two-Mode Onboarding in onboarding-wizard.js; Guest Self-Onboarding in onboard-guest.ejs)
    const bindImageBase64Input = (fileInputId, hiddenInputId) => {
        const fileEl = document.getElementById(fileInputId);
        const hiddenEl = document.getElementById(hiddenInputId);
        if (!fileEl || !hiddenEl) return;
        fileEl.addEventListener('change', () => {
            const file = fileEl.files && fileEl.files[0];
            if (!file) {
                hiddenEl.value = '';
                return;
            }
            const reader = new FileReader();
            reader.onload = () => {
                hiddenEl.value = typeof reader.result === 'string' ? reader.result : '';
            };
            reader.readAsDataURL(file);
        });
    };
    bindImageBase64Input('gpIdFile', 'guestProfileIdBase64');
});
