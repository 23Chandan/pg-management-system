const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { handleApiUnauthorized, requireAuth, requireRole, getDashboardPathForRole } = require('../middleware/authMiddleware');
const { setFlash, setPaymentConfirmation, setPaidReceipt, setWhatsAppShareBanner, setWhatsAppWarning, setOnboardingSummary } = require('../middleware/flash');
const { buildWhatsAppLink } = require('../services/whatsappHelper');
const { resolveFrontendBaseUrl } = require('../services/appUrl');

const router = express.Router();

function safeRedirectPath(req, fallback) {
    const candidate = req.body?.returnTo || req.get('Referer') || fallback;
    if (typeof candidate === 'string' && candidate.startsWith('/') && !candidate.startsWith('//')) {
        return candidate;
    }
    try {
        const parsed = new URL(candidate);
        if (parsed.pathname.startsWith('/')) {
            return `${parsed.pathname}${parsed.search}`;
        }
    } catch {
        // fallback below
    }
    return fallback;
}

router.use(requireAuth, requireRole('SuperAdmin', 'PgOwner', 'PgManager'));

router.post('/rooms', requireRole('SuperAdmin', 'PgOwner'), async (req, res) => {
    const back = safeRedirectPath(req, '/owner');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const bedLabels = req.body.bedLabels
            ? req.body.bedLabels.split(',').map(s => s.trim()).filter(Boolean)
            : null;

        await api.post('/api/rooms', {
            propertyId: Number(req.body.propertyId),
            roomNumber: req.body.roomNumber,
            floor: Number(req.body.floor || 1),
            sharingType: req.body.sharingType,
            baseRent: Number(req.body.baseRent),
            securityDeposit: null,
            isAc: req.body.isAc === 'on' || req.body.isAc === 'true',
            hasAttachedBathroom: req.body.hasAttachedBathroom === 'on' || req.body.hasAttachedBathroom === 'true',
            bedLabels: bedLabels && bedLabels.length > 0 ? bedLabels : null,
            bedCount: bedLabels && bedLabels.length > 0 ? null : Number(req.body.bedCount || 1)
        });
        setFlash(res, 'success', `Room ${req.body.roomNumber} created successfully.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to create room.'));
    }

    return res.redirect(back);
});

router.post('/beds/:id/status', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.patch(`/api/beds/${req.params.id}/status`, {
            status: req.body.status
        });
        setFlash(res, 'success', `Bed status updated to ${req.body.status}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update bed status.'));
    }

    return res.redirect(back);
});

router.post('/bookings', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/payments/cashfree-link/return?link_id={link_id}`;
    const rawMode = req.body.paymentMode || 'Cash';
    const paymentMethod = req.body.paymentMethod || (rawMode === 'Online' ? 'Cashfree' : (rawMode === 'DirectUpi' ? 'DirectUpi' : 'Cash'));
    const paymentMode = paymentMethod === 'Cashfree' || rawMode === 'Online' ? 'Online' : 'Cash';
    const cashReceived = req.body.cashReceived === 'on' || req.body.cashReceived === 'true';

    try {
        const { data } = await api.post('/api/bookings', {
            bedId: Number(req.body.bedId),
            guestName: req.body.guestName,
            guestPhone: req.body.guestPhone,
            guestEmail: req.body.guestEmail || null,
            expectedCheckInDate: req.body.expectedCheckInDate,
            tokenAmount: Number(req.body.tokenAmount || 0),
            paymentMode,
            paymentMethod,
            notes: req.body.notes || null,
            utrReference: req.body.utrReference || null,
            cashReceived,
            paymentStatus: paymentMode === 'Cash' && cashReceived ? 'Paid' : 'Pending',
            returnUrl
        });
        if (data?.payment?.paymentMode === 'Online' && data.payment.paymentLink) {
            setPaymentConfirmation(res, data.payment);
            setFlash(res, 'success', 'Advance booking created! Copy or open the Cashfree Sandbox Payment Link below.');
        } else {
            setFlash(res, 'success', 'Advance booking created and bed locked to Reserved.');
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to create advance booking.'));
    }

    return res.redirect(back);
});

router.post('/bookings/:id/payment', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.patch(`/api/bookings/${req.params.id}/payment`, {
            paymentStatus: req.body.paymentStatus || 'Paid'
        });
        setFlash(res, 'success', 'Booking payment status updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update booking payment.'));
    }

    return res.redirect(back);
});

router.post('/bookings/:id/cancel', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/bookings/${req.params.id}/cancel`, {
            paymentStatus: req.body.paymentStatus || null
        });
        setFlash(res, 'info', 'Booking cancelled and bed unlocked to Available.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to cancel booking.'));
    }

    return res.redirect(back);
});

router.post('/bookings/:id/check-in', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/bookings/${req.params.id}/check-in`, {
            guestUserId: req.body.guestUserId ? Number(req.body.guestUserId) : null,
            fullName: req.body.fullName || null,
            email: req.body.email || null,
            phone: req.body.phone || null,
            password: req.body.password || null,
            checkInDate: req.body.checkInDate || null,
            agreedMonthlyRent: req.body.agreedMonthlyRent ? Number(req.body.agreedMonthlyRent) : null,
            depositPaid: req.body.depositPaid ? Number(req.body.depositPaid) : null,
            idProofNumber: req.body.idProofNumber || null,
            markBookingPaymentPaid: req.body.markBookingPaymentPaid === 'on' || req.body.markBookingPaymentPaid === 'true'
        });
        setFlash(res, 'success', 'Booking checked in! Guest stay is active and bed is Occupied.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to check in booking.'));
    }

    return res.redirect(back);
});

router.post('/guests/register', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=guests`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/payments/cashfree-link/return?link_id={link_id}`;
    const paymentMode = req.body.paymentMode === 'Online' ? 'Online' : 'Cash';
    const cashReceived = req.body.cashReceived === 'on' || req.body.cashReceived === 'true';
    const rawPassword = String(req.body.password || '').trim();
    const digits = String(req.body.phone || '').replace(/\D/g, '');
    const resolvedPassword = rawPassword.length >= 6
        ? rawPassword
        : `Pg@${(digits.slice(-6) || '123456').padStart(6, '0')}`;

    try {
        const { data } = await api.post('/api/users', {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: resolvedPassword,
            role: 'Guest',
            ownerId: req.selectedOwnerId || null,
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null,
            dateOfBirth: req.body.dateOfBirth || null,
            paymentMode,
            cashReceived,
            registrationPaymentAmount: req.body.registrationPaymentAmount ? Number(req.body.registrationPaymentAmount) : null,
            returnUrl
        });
        if (data?.payment?.paymentMode === 'Online' && data.payment.paymentLink) {
            setPaymentConfirmation(res, data.payment);
            setFlash(res, 'success', 'Guest account created! Copy or open the Cashfree Sandbox Payment Link below.');
        } else {
            setFlash(res, 'success', `Guest account created for ${req.body.fullName}.`);
        }
        if (data?.whatsAppNotificationWarning) {
            setWhatsAppWarning(res, `Guest registered, but WhatsApp notification failed: ${data.whatsAppWarningMessage || 'check logs.'}`);
        }
        if (data?.id) {
            return res.redirect(`${basePath}/guests/${data.id}`);
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to register guest account.'));
    }

    return res.redirect(back);
});

router.post('/guests/check-in', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=guests`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/payments/cashfree-link/return?link_id={link_id}`;
    const paymentMode = req.body.paymentMode === 'Online' ? 'Online' : 'Cash';
    const cashReceived = req.body.cashReceived === 'on' || req.body.cashReceived === 'true';

    try {
        const { data } = await api.post('/api/guests/check-in', {
            bedId: Number(req.body.bedId),
            guestUserId: req.body.guestUserId ? Number(req.body.guestUserId) : null,
            fullName: req.body.fullName || null,
            email: req.body.email || null,
            phone: req.body.phone || null,
            password: req.body.password || null,
            dateOfBirth: req.body.dateOfBirth || null,
            checkInDate: req.body.checkInDate || null,
            agreedMonthlyRent: req.body.agreedMonthlyRent ? Number(req.body.agreedMonthlyRent) : null,
            depositPaid: req.body.depositPaid ? Number(req.body.depositPaid) : null,
            idProofNumber: req.body.idProofNumber || null,
            paymentMode,
            cashReceived,
            registrationPaymentAmount: req.body.registrationPaymentAmount ? Number(req.body.registrationPaymentAmount) : null,
            returnUrl
        });
        if (data?.payment?.paymentMode === 'Online' && data.payment.paymentLink) {
            setPaymentConfirmation(res, data.payment);
            setFlash(res, 'success', 'Guest checked in! Copy or open the Cashfree Sandbox Payment Link below.');
        } else {
            setFlash(res, 'success', 'Walk-in guest checked in and bed marked Occupied.');
        }
        if (data?.whatsAppNotificationWarning) {
            setWhatsAppWarning(res, `Guest registered, but WhatsApp notification failed: ${data.whatsAppWarningMessage || 'check logs.'}`);
        }
        if (data?.guestUserId) {
            return res.redirect(`${basePath}/guests/${data.guestUserId}`);
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to complete guest check-in.'));
    }

    return res.redirect(back);
});

router.post('/onboarding-payments/:id/verify', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=payments');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post(`/api/onboarding-payments/${req.params.id}/verify`);
        if (data.resultStatus === 'paid' || data.resultStatus === 'already_paid') {
            setPaidReceipt(res, data.payment);
            setFlash(
                res,
                'success',
                `Payment Successful! (${data.payment.guestName} · INR ${Number(data.payment.amount).toFixed(2)} · Ref: ${data.payment.transactionId || data.payment.cashfreeLinkId}).`
            );
        } else {
            setFlash(
                res,
                'warning',
                `Cashfree payment link status is ${data.cashfreeLinkStatus || 'ACTIVE'} (still Pending).`
            );
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to verify Cashfree payment link status.'));
    }

    return res.redirect(back);
});

router.post('/onboarding-payments/:id/mark-cash-paid', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=payments');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post(`/api/onboarding-payments/${req.params.id}/mark-cash-paid`, {
            transactionId: req.body.transactionId || null
        });
        setPaidReceipt(res, data);
        setFlash(res, 'success', `Payment Successful! Cash payment for ${data.guestName} (INR ${Number(data.amount).toFixed(2)}) marked as Paid.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to mark cash payment as paid.'));
    }

    return res.redirect(back);
});

router.post('/onboarding-payments/:id/send-reminder', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=payments');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/payments/cashfree-link/return?link_id={link_id}`;

    try {
        const { data } = await api.post(`/api/onboarding-payments/${req.params.id}/send-reminder`, {
            returnUrl
        });
        if (data.provider === 'WaLink' && data.whatsappShareUrl) {
            setWhatsAppShareBanner(res, {
                title: 'WhatsApp Payment Reminder Ready',
                subtitle: `Click "Send on WhatsApp" below to send the payment reminder to ${data.normalizedPhone || 'the guest'}.`,
                whatsappShareUrl: data.whatsappShareUrl,
                autoOpen: true
            });
            setFlash(res, 'success', `WhatsApp reminder link ready for ${data.normalizedPhone || 'guest'}. Click "Send on WhatsApp" below.`);
        } else if (data.success) {
            const modeNote = data.simulated
                ? 'Simulated (check backend logs for full message & link)'
                : `ID: ${data.externalId || 'sent'}${data.usedTemplateFallback ? ' — template fallback used (reply once to sandbox number for full payment link text)' : ' (payment link included)'}`;
            setFlash(res, 'success', `WhatsApp reminder sent to ${data.normalizedPhone || 'guest'} (${modeNote}).`);
        } else {
            setFlash(res, 'danger', data.errorMessage || 'WhatsApp reminder failed.');
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send WhatsApp reminder.'));
    }

    return res.redirect(back);
});

router.post('/onboarding-payments/send-due-reminders', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=payments');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/payments/cashfree-link/return?link_id={link_id}`;

    try {
        const { data } = await api.post('/api/onboarding-payments/send-due-reminders', {
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null,
            mode: req.body.payMode || null,
            type: req.body.payType || null,
            returnUrl
        });
        setFlash(
            res,
            data.failedCount > 0 && data.sentCount === 0 ? 'warning' : 'success',
            `Pending payment reminders: ${data.sentCount}/${data.totalPending} sent, ${data.failedCount} failed, ${data.templateFallbackCount} template fallback(s).`
        );
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send pending payment reminders.'));
    }

    return res.redirect(back);
});

router.post('/onboarding-payments/sync-pending', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const propertyId = req.body?.propertyId || req.query?.propertyId;
        const { data } = await api.post('/api/onboarding-payments/sync-pending', null, {
            params: propertyId ? { propertyId: Number(propertyId) } : {}
        });
        if (data.newlyPaidCount > 0 && data.newlyPaidPayments?.length > 0) {
            const first = data.newlyPaidPayments[0];
            setPaidReceipt(res, first);
            setFlash(
                res,
                'success',
                `Payment Successful! Verified ${data.newlyPaidCount} payment(s) (${first.guestName} · INR ${Number(first.amount).toFixed(2)}).`
            );
        }
        return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({ message: extractApiError(err) });
    }
});

router.post('/stays/:stayId/check-out', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    const settlementMode = String(req.body.settlementMode || 'RefundAndCheckOut').trim();

    try {
        await api.post(`/api/guests/stays/${req.params.stayId}/check-out`, {
            checkOutDate: req.body.checkOutDate || null,
            markBedMaintenance: req.body.markBedMaintenance === 'on' || req.body.markBedMaintenance === 'true',
            depositRefundedAmount: req.body.depositRefundedAmount !== undefined && req.body.depositRefundedAmount !== ''
                ? Number(req.body.depositRefundedAmount)
                : null,
            damageDeductionAmount: req.body.damageDeductionAmount !== undefined && req.body.damageDeductionAmount !== ''
                ? Number(req.body.damageDeductionAmount)
                : null,
            checkoutNotes: req.body.checkoutNotes || null,
            settlementMode,
            appliedDepositAmount: req.body.appliedDepositAmount !== undefined && req.body.appliedDepositAmount !== ''
                ? Number(req.body.appliedDepositAmount)
                : null
        });
        const flashMsg = settlementMode === 'AdjustCurrentBill'
            ? 'Security deposit adjusted against current month bill.'
            : (settlementMode === 'AdjustNextMonthBill'
                ? 'Security deposit adjusted against next month rent.'
                : 'Guest checked out, deposit settlement recorded, and bed status updated.');
        setFlash(res, 'success', flashMsg);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to check out guest.'));
    }

    return res.redirect(back);
});

router.post('/invoices/generate-monthly', async (req, res) => {
    const back = safeRedirectPath(req, '/owner');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/invoices/generate-monthly', {
            billingMonth: req.body.billingMonth || null,
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null
        });
        setFlash(
            res,
            'success',
            `Monthly billing (${data.billingMonth}): created ${data.createdCount} invoice(s), skipped ${data.skippedExistingCount}.`
        );
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to generate monthly invoices.'));
    }

    return res.redirect(back);
});

router.post('/invoices/generate-for-stay', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post('/api/invoices/generate-for-stay', {
            stayId: Number(req.body.stayId),
            billingMonth: req.body.billingMonth || null,
            electricityCharges: Number(req.body.electricityCharges || 0),
            otherCharges: Number(req.body.otherCharges || 0),
            discount: Number(req.body.discount || 0)
        });
        setFlash(res, 'success', 'Pro-rata/monthly invoice generated for stay.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to generate stay invoice.'));
    }

    return res.redirect(back);
});

router.post('/invoices/apply-late-fees', async (req, res) => {
    const back = safeRedirectPath(req, '/owner');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/invoices/apply-late-fees', {
            asOfDate: req.body.asOfDate || null,
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null
        });
        const updatedCount = Number(data.updatedInvoicesCount || 0);
        const addedAmount = Number(data.totalLateFeesAdded || 0);
        if (updatedCount > 0 && addedAmount > 0) {
            setFlash(
                res,
                'success',
                `Late fee applied: INR ${addedAmount.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} across ${updatedCount} invoice(s).`
            );
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to apply late fees.'));
    }

    return res.redirect(back);
});

router.post('/invoices/preview-pro-rata', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/invoices/calculate-pro-rata', {
            stayId: req.body.stayId ? Number(req.body.stayId) : null,
            agreedMonthlyRent: req.body.agreedMonthlyRent ? Number(req.body.agreedMonthlyRent) : null,
            checkInDate: req.body.checkInDate || null,
            checkOutDate: req.body.checkOutDate || null,
            billingMonth: req.body.billingMonth || null
        });
        return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({ message: extractApiError(err) });
    }
});

router.post('/invoices/:id/charges', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.patch(`/api/invoices/${req.params.id}/charges`, {
            electricityCharges: Number(req.body.electricityCharges || 0),
            otherCharges: Number(req.body.otherCharges || 0),
            lateFee: Number(req.body.lateFee || 0),
            discount: Number(req.body.discount || 0)
        });
        setFlash(res, 'success', 'Invoice charges updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update invoice charges.'));
    }

    return res.redirect(back);
});

router.post('/invoices/:id/manual-payment', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/invoices/${req.params.id}/payments/manual`, {
            amount: Number(req.body.amount),
            paymentMode: req.body.paymentMode,
            referenceNumber: req.body.referenceNumber || null
        });
        setFlash(res, 'success', `Recorded payment of INR ${req.body.amount}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to record manual payment.'));
    }

    return res.redirect(back);
});

router.post('/billing-rules', async (req, res) => {
    const back = safeRedirectPath(req, '/owner?tab=billing');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        await api.post('/api/billing-rules', {
            propertyId: Number(req.body.propertyId),
            roomId: req.body.roomId ? Number(req.body.roomId) : null,
            ruleType: req.body.ruleType,
            rentDeltaAmount: req.body.rentDeltaAmount ? Number(req.body.rentDeltaAmount) : null,
            effectiveMonth: req.body.effectiveMonth || null,
            lateFeeType: req.body.lateFeeType || null,
            lateFeeAmount: req.body.lateFeeAmount ? Number(req.body.lateFeeAmount) : null,
            graceDays: req.body.graceDays !== undefined && req.body.graceDays !== '' ? Number(req.body.graceDays) : 2,
            maxLateFeeCap: req.body.maxLateFeeCap ? Number(req.body.maxLateFeeCap) : null,
            note: req.body.note || null
        });
        setFlash(res, 'success', 'Billing rule saved.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to save billing rule.'));
    }
    return res.redirect(back);
});

router.post('/billing-rules/:id/toggle', async (req, res) => {
    const back = safeRedirectPath(req, '/owner?tab=billing');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        await api.patch(`/api/billing-rules/${req.params.id}/toggle`);
        setFlash(res, 'success', 'Billing rule status updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update billing rule.'));
    }
    return res.redirect(back);
});

router.post('/billing-rules/:id/delete', async (req, res) => {
    const back = safeRedirectPath(req, '/owner?tab=billing');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        await api.delete(`/api/billing-rules/${req.params.id}`);
        setFlash(res, 'success', 'Billing rule deleted.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to delete billing rule.'));
    }
    return res.redirect(back);
});

router.post('/billing-rules/:id/notify-guests', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const { data } = await api.post(`/api/billing-rules/${req.params.id}/notify-guests`);
        return res.json(data);
    } catch (err) {
        if (err.response?.status === 401) {
            return res.status(401).json({ message: 'Session expired. Please sign in again.' });
        }
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Failed to notify affected guests.')
        });
    }
});

router.post('/invoices/:id/mark-reminded', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/mark-reminded`);
        return res.json(data);
    } catch (err) {
        if (err.response?.status === 401) {
            return res.status(401).json({ message: 'Session expired. Please sign in again.' });
        }
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Failed to mark invoice as reminded.')
        });
    }
});

router.post('/invoices/:id/send-reminder', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=billing');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const wantsJson = Boolean(req.xhr || (req.headers.accept && req.headers.accept.includes('application/json')));

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/send-reminder`);
        if (wantsJson) {
            return res.json(data);
        }
        if (data.provider === 'WaLink' && data.whatsappShareUrl) {
            setWhatsAppShareBanner(res, {
                title: 'WhatsApp Rent Reminder Ready',
                subtitle: `Click "Send on WhatsApp" below to message ${data.normalizedPhone || 'the guest'}.`,
                whatsappShareUrl: data.whatsappShareUrl,
                autoOpen: true
            });
            setFlash(res, 'success', `WhatsApp rent reminder link ready for ${data.normalizedPhone || 'guest'}.`);
        } else if (data.success) {
            const modeNote = data.simulated
                ? 'Simulated'
                : `ID: ${data.externalId || 'sent'}${data.usedTemplateFallback ? ' (template fallback)' : ''}`;
            setFlash(res, 'success', `WhatsApp rent reminder sent to ${data.normalizedPhone || 'guest'} (${modeNote}).`);
        } else {
            setFlash(res, 'danger', data.errorMessage || 'Failed to send WhatsApp rent reminder.');
        }
    } catch (err) {
        if (wantsJson) {
            if (err.response?.status === 401) {
                return res.status(401).json({ message: 'Session expired. Please sign in again.' });
            }
            return res.status(err.response?.status || 400).json({
                message: extractApiError(err, 'Failed to send WhatsApp rent reminder.')
            });
        }
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send WhatsApp rent reminder.'));
    }

    return res.redirect(back);
});

router.post('/invoices/send-reminders-bulk', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=billing');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const wantsJson = Boolean(req.xhr || (req.headers.accept && req.headers.accept.includes('application/json')));
    const propertyId = req.body?.propertyId ? Number(req.body.propertyId) : null;
    const overdueOnly = Boolean(req.body?.overdueOnly);
    const applyLateFee = Boolean(req.body?.applyLateFee);
    const invoiceIds = Array.isArray(req.body?.invoiceIds)
        ? req.body.invoiceIds.map(Number).filter(n => Number.isInteger(n) && n > 0)
        : null;

    try {
        const { data } = await api.post('/api/invoices/send-reminders-bulk', {
            propertyId,
            overdueOnly,
            applyLateFee,
            ...(invoiceIds && invoiceIds.length > 0 ? { invoiceIds } : {})
        });
        if (wantsJson) {
            return res.json(data);
        }
        setFlash(
            res,
            data.failedCount > 0 && data.sentCount === 0 ? 'warning' : 'success',
            `Bulk rent reminders: ${data.sentCount} sent, ${data.failedCount} failed (${data.totalUnpaid} unpaid).`
        );
    } catch (err) {
        if (wantsJson) {
            if (err.response?.status === 401) {
                return res.status(401).json({ message: 'Session expired. Please sign in again.' });
            }
            return res.status(err.response?.status || 400).json({
                message: extractApiError(err, 'Failed to send bulk WhatsApp rent reminders.')
            });
        }
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send bulk WhatsApp rent reminders.'));
    }

    return res.redirect(back);
});

router.post('/communications/festival-broadcast', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=communications');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    const rawChannels = req.body.channels;
    const channels = Array.isArray(rawChannels)
        ? rawChannels
        : rawChannels
            ? [rawChannels]
            : [];

    try {
        const { data } = await api.post('/api/communications/festival-broadcast', {
            festivalName: req.body.festivalName,
            messageBody: req.body.messageBody,
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null,
            channels,
            activeGuestsOnly: req.body.activeGuestsOnly === 'on' || req.body.activeGuestsOnly === 'true',
            ownerId: req.selectedOwnerId || null
        });
        setFlash(
            res,
            'success',
            `${data.festivalName} broadcast sent to ${data.totalRecipients} guest(s): ${data.sentCount} delivered, ${data.failedCount} failed.`
        );
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send festival broadcast.'));
    }

    return res.redirect(back);
});

router.post('/communications/run-daily-jobs', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=communications');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/communications/run-daily-jobs', {
            asOfDate: req.body.asOfDate || null,
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null,
            ownerId: req.selectedOwnerId || null
        });
        setFlash(
            res,
            'success',
            `Daily worker (${data.asOfDate}): T-3 reminders=${data.tMinus3RemindersSent}, Overdue=${data.overdueRemindersSent}, Birthdays=${data.birthdayWishesSent}, Failed=${data.failedCount}.`
        );
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to run daily notification jobs.'));
    }

    return res.redirect(back);
});

router.post('/communications/test-whatsapp', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=communications');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/communications/test-whatsapp', {
            phone: req.body.phone,
            message: req.body.message || null,
            mode: req.body.mode || 'auto',
            templateName: req.body.templateName || 'hello_world',
            languageCode: req.body.languageCode || 'en_US'
        });

        if (data.provider === 'WaLink' && data.whatsappShareUrl) {
            setWhatsAppShareBanner(res, {
                title: 'WhatsApp Test Link Ready',
                subtitle: `Recipient: ${data.normalizedPhone}`,
                whatsappShareUrl: data.whatsappShareUrl,
                autoOpen: true
            });
            setFlash(res, 'success', `WhatsApp Click-to-Chat link ready for ${data.normalizedPhone}. Click "Send on WhatsApp" below.`);
        } else if (data.success) {
            const statusText = data.simulated
                ? `Simulated (set WhatsApp:Enabled=true with real credentials in appsettings.Development.json).`
                : `HTTP ${data.httpStatusCode || 200}, Mode=${data.modeUsed}, To=${data.normalizedPhone}, Wamid=${data.externalId || '-'}`;
            setFlash(res, 'success', `Test WhatsApp succeeded! ${statusText}`);
        } else {
            setFlash(
                res,
                'danger',
                `Test WhatsApp failed (To=${data.normalizedPhone}, HTTP=${data.httpStatusCode || '-'}): ${data.errorMessage}`
            );
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send test WhatsApp message.'));
    }

    return res.redirect(back);
});

// Phase 6: Expenses, Electricity, Complaints, Food Menu, Notices, UPI Approvals, QR Onboarding Approvals
router.post('/expenses', async (req, res) => {
    const back = safeRedirectPath(req, '/owner?tab=operations');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post('/api/expenses', {
            propertyId: Number(req.body.propertyId),
            category: req.body.category,
            amount: Number(req.body.amount),
            expenseDate: req.body.expenseDate,
            notes: req.body.notes || null
        });
        setFlash(res, 'success', 'Property expense recorded in ledger.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to record property expense.'));
    }

    return res.redirect(back);
});

router.post('/expenses/:id/delete', requireRole('SuperAdmin', 'PgOwner'), async (req, res) => {
    const back = safeRedirectPath(req, '/owner?tab=operations');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.delete(`/api/expenses/${req.params.id}`);
        setFlash(res, 'info', 'Expense record deleted.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to delete expense record.'));
    }

    return res.redirect(back);
});

router.post('/electricity', async (req, res) => {
    const back = safeRedirectPath(req, '/owner?tab=operations');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/electricity', {
            roomId: Number(req.body.roomId),
            billingMonth: req.body.billingMonth,
            previousReading: Number(req.body.previousReading),
            currentReading: Number(req.body.currentReading),
            ratePerUnit: Number(req.body.ratePerUnit)
        });
        setFlash(
            res,
            'success',
            `Room ${data.roomNumber} (${data.billingMonth}): ${data.unitsConsumed} units = INR ${Number(data.totalBill).toFixed(2)} (INR ${Number(data.splitPerTenant).toFixed(2)}/tenant across ${data.activeTenantsCount} active tenant(s); updated ${data.updatedInvoicesCount} invoice(s)).`
        );
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to record electricity reading.'));
    }

    return res.redirect(back);
});

router.post('/complaints', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post('/api/complaints', {
            propertyId: req.body.propertyId ? Number(req.body.propertyId) : null,
            guestStayId: req.body.guestStayId ? Number(req.body.guestStayId) : null,
            title: req.body.title,
            description: req.body.description,
            category: req.body.category
        });
        setFlash(res, 'success', 'Maintenance complaint logged.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to log maintenance complaint.'));
    }

    return res.redirect(back);
});

router.post('/complaints/:id/status', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.patch(`/api/complaints/${req.params.id}/status`, {
            status: req.body.status,
            resolutionNotes: req.body.resolutionNotes || null
        });
        setFlash(res, 'success', `Complaint marked as ${req.body.status}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update complaint status.'));
    }

    return res.redirect(back);
});

router.post('/food-menus', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.put('/api/food-menus', {
            propertyId: Number(req.body.propertyId),
            dayOfWeek: req.body.dayOfWeek,
            breakfast: req.body.breakfast,
            lunch: req.body.lunch,
            dinner: req.body.dinner
        });
        setFlash(res, 'success', `Food menu updated for ${req.body.dayOfWeek}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to save food menu.'));
    }

    return res.redirect(back);
});

router.post('/notices', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post('/api/notices', {
            propertyId: Number(req.body.propertyId),
            title: req.body.title,
            content: req.body.content
        });
        setFlash(res, 'success', 'Notice posted to property notice board.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to publish notice.'));
    }

    return res.redirect(back);
});

router.post('/notices/:id/delete', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.delete(`/api/notices/${req.params.id}`);
        setFlash(res, 'info', 'Notice removed.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to delete notice.'));
    }

    return res.redirect(back);
});

router.post('/invoices/payments/:paymentId/approve', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/invoices/payments/${req.params.paymentId}/approve`);
        setFlash(res, 'success', 'UPI payment proof approved and invoice balance updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to approve UPI payment proof.'));
    }

    return res.redirect(back);
});

router.post('/invoices/payments/:paymentId/reject', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/invoices/payments/${req.params.paymentId}/reject`, {
            rejectionReason: req.body.rejectionReason || null
        });
        setFlash(res, 'info', 'UPI payment proof rejected.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to reject UPI payment proof.'));
    }

    return res.redirect(back);
});

router.post('/stays/:stayId/approve-onboarding', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/guests/stays/${req.params.stayId}/approve-onboarding`, {
            bedId: Number(req.body.bedId),
            checkInDate: req.body.checkInDate || null,
            agreedMonthlyRent: req.body.agreedMonthlyRent ? Number(req.body.agreedMonthlyRent) : null,
            depositPaid: req.body.depositPaid ? Number(req.body.depositPaid) : null
        });
        setFlash(res, 'success', 'QR Self-Onboarding approved! Bed assigned and guest stay activated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to approve onboarding request.'));
    }

    return res.redirect(back);
});

router.post('/stays/:stayId/reject-onboarding', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=community');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/guests/stays/${req.params.stayId}/reject-onboarding`);
        setFlash(res, 'info', 'QR Self-Onboarding request rejected.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to reject onboarding request.'));
    }

    return res.redirect(back);
});

// Two-Mode Guest Onboarding (Manual & WhatsApp Self-Onboarding)
router.post('/onboarding/manual', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=onboarding`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const frontendBaseUrl = resolveFrontendBaseUrl(req);
    const todayIso = new Date().toISOString().slice(0, 10);

    try {
        const rawManualMode = req.body.manualPaymentMode || 'NotPaid';
        const awaitingScreenshot = rawManualMode === 'Upi' && (req.body.awaitingScreenshot === 'true' || req.body.awaitingScreenshot === true);
        const mappedManualMode = (rawManualMode === 'Cashfree' || awaitingScreenshot) ? 'NotPaid' : rawManualMode;
        const resolvedMethod = req.body.paymentMethod || (rawManualMode === 'Cashfree'
            ? 'Cashfree'
            : (rawManualMode === 'Upi' ? 'DirectUpi' : (rawManualMode === 'Cash' ? 'Cash' : null)));

        const { data } = await api.post('/api/onboarding-invites/manual', {
            bedId: Number(req.body.bedId),
            fullName: req.body.fullName,
            whatsAppNumber: req.body.whatsAppNumber,
            email: req.body.email || null,
            checkInDate: req.body.checkInDate || todayIso,
            agreedMonthlyRent: Number(req.body.agreedMonthlyRent || 0),
            securityDepositAmount: Number(req.body.securityDepositAmount || 0),
            initialPaymentOption: req.body.initialPaymentOption || 'RentAndDeposit',
            billingCycleType: req.body.billingCycleType || 'Anniversary',
            bookingId: req.body.bookingId ? Number(req.body.bookingId) : null,
            dateOfBirth: req.body.dateOfBirth || null,
            gender: req.body.gender || null,
            permanentAddress: req.body.permanentAddress || null,
            occupationOrCollege: req.body.occupationOrCollege || null,
            emergencyContactName: req.body.emergencyContactName || null,
            emergencyContactPhone: req.body.emergencyContactPhone || null,
            idProofType: req.body.idProofType || null,
            idProofLast4: req.body.idProofLast4 || null,
            idProofBase64: req.body.idProofBase64 || null,
            manualPaymentMode: mappedManualMode,
            paymentMethod: resolvedMethod,
            awaitingScreenshot,
            paymentReference: req.body.paymentReference || null,
            frontendBaseUrl
        });
        const waShareUrl = data.whatsappShareUrl || data.whatsAppDispatch?.whatsappShareUrl || '';
        if (waShareUrl && data.whatsAppDispatch?.provider === 'WaLink') {
            setWhatsAppShareBanner(res, {
                title: `Onboarding Summary — ${data.stay.guestName}`,
                subtitle: `Bed ${data.stay.bedLabel} · Invoice #${data.initialInvoice.id} (${data.initialInvoice.status} · INR ${Number(data.initialInvoice.totalAmount).toFixed(2)})`,
                onboardingUrl: data.directPayPageUrl || `${frontendBaseUrl}/pay/${data.initialInvoice.id}`,
                whatsappShareUrl: waShareUrl,
                autoOpen: false
            });
        }
        const invoiceBadge = data.initialInvoice?.status === 'Paid' ? 'Paid' : 'Unpaid';
        setFlash(
            res,
            'success',
            `Guest ${data.stay.guestName} onboarded to Bed ${data.stay.bedLabel}! Invoice #${data.initialInvoice.id} (${invoiceBadge} · INR ${Number(data.initialInvoice.totalAmount).toFixed(2)}) created.`
        );
        setOnboardingSummary(res, {
            guestId: data.stay?.guestUserId,
            guestName: data.stay?.guestName,
            guestPhone: data.stay?.guestPhone,
            propertyName: data.stay?.propertyName,
            roomNumber: data.stay?.roomNumber,
            bedLabel: data.stay?.bedLabel,
            checkInDate: data.stay?.checkInDate,
            invoiceId: data.initialInvoice?.id,
            billingMonth: data.initialInvoice?.billingMonth,
            baseRent: data.initialInvoice?.baseRent,
            depositAmount: data.initialInvoice?.otherCharges,
            totalAmount: data.initialInvoice?.totalAmount,
            invoiceStatus: data.initialInvoice?.status,
            directPayUrl: data.directPayPageUrl || `${frontendBaseUrl}/pay/${data.initialInvoice?.id}`,
            cashfree: data.cashfree || null,
            whatsapp: data.whatsappStatus || {
                sent: Boolean(data.whatsAppDispatch?.success),
                simulated: Boolean(data.whatsAppDispatch?.simulated),
                error: data.whatsAppWarningMessage || null
            }
        });
        if (data.whatsAppNotificationWarning) {
            setWhatsAppWarning(
                res,
                `Guest registered, but WhatsApp notification failed: ${data.whatsAppWarningMessage || 'check logs.'}`
            );
        }
        if (data.stay?.guestUserId) {
            return res.redirect(`${basePath}/guests/${data.stay.guestUserId}`);
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to complete manual guest onboarding.'));
    }

    return res.redirect(back);
});

function applyInviteDispatchFeedback(res, data, isResend = false) {
    const inviteMessage = `Welcome to ${data.propertyName}, ${data.guestName}! Your bed (${data.roomNumber}-${data.bedLabel}) is reserved. Please complete your registration here: ${data.onboardingUrl}`;
    const waShareUrl = data.whatsappShareUrl || data.whatsAppDispatch?.whatsappShareUrl || buildWhatsAppLink(data.whatsAppNumber, inviteMessage);
    const isWaLink = !data.whatsAppDispatch || data.whatsAppDispatch.provider === 'WaLink';
    const directSent = !isWaLink && Boolean(data.whatsAppDispatch?.success);

    if (waShareUrl) {
        setWhatsAppShareBanner(res, {
            title: directSent
                ? `WhatsApp Welcome Sent — ${data.guestName}`
                : `Self-Onboarding Invite Ready — ${data.guestName}`,
            subtitle: `${data.propertyName} · Room ${data.roomNumber}-${data.bedLabel} · ${data.whatsAppNumber}`,
            onboardingUrl: data.onboardingUrl,
            whatsappShareUrl: waShareUrl,
            autoOpen: isWaLink
        });
    }

    if (directSent) {
        const modeNote = data.whatsAppDispatch.simulated ? 'simulated' : `ID: ${data.whatsAppDispatch.externalId || 'sent'}`;
        setFlash(
            res,
            'success',
            isResend
                ? `WhatsApp welcome template resent directly to ${data.whatsAppDispatch.normalizedPhone || data.whatsAppNumber} (${modeNote}).`
                : `Bed ${data.roomNumber}-${data.bedLabel} reserved for ${data.guestName}! WhatsApp welcome template sent directly to ${data.whatsAppDispatch.normalizedPhone || data.whatsAppNumber} (${modeNote}).`
        );
    } else if (!isWaLink && data.whatsAppDispatch && !data.whatsAppDispatch.success) {
        setFlash(
            res,
            'success',
            isResend
                ? `Onboarding link refreshed for ${data.guestName}. Copy or open the fallback WhatsApp link below.`
                : `Bed ${data.roomNumber}-${data.bedLabel} reserved for ${data.guestName}.`
        );
        setWhatsAppWarning(
            res,
            `Direct WhatsApp template failed: ${data.whatsAppDispatch.errorMessage || 'check Meta Cloud logs.'} You can still share the link below.`
        );
    } else {
        setFlash(
            res,
            'success',
            `Bed ${data.roomNumber}-${data.bedLabel} reserved for ${data.guestName}! Click "Send on WhatsApp" below to send the invite link.`
        );
    }
}

router.post('/onboarding/invite', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=onboarding`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const frontendBaseUrl = resolveFrontendBaseUrl(req);
    const todayIso = new Date().toISOString().slice(0, 10);

    try {
        const { data } = await api.post('/api/onboarding-invites/invite', {
            bedId: Number(req.body.bedId),
            guestName: req.body.guestName,
            whatsAppNumber: req.body.whatsAppNumber,
            checkInDate: req.body.checkInDate || todayIso,
            agreedMonthlyRent: Number(req.body.agreedMonthlyRent || 0),
            securityDepositAmount: Number(req.body.securityDepositAmount || 0),
            initialPaymentOption: req.body.initialPaymentOption || 'RentAndDeposit',
            billingCycleType: req.body.billingCycleType || 'Anniversary',
            frontendBaseUrl
        });
        applyInviteDispatchFeedback(res, data, false);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to send self-onboarding invite.'));
    }

    return res.redirect(back);
});

router.post('/onboarding/:id/resend', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=onboarding');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const frontendBaseUrl = resolveFrontendBaseUrl(req);

    try {
        const { data } = await api.post(`/api/onboarding-invites/${req.params.id}/resend`, null, {
            params: { frontendBaseUrl }
        });
        applyInviteDispatchFeedback(res, data, true);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to prepare WhatsApp invite link.'));
    }

    return res.redirect(back);
});

router.post('/onboarding/:id/cancel', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=onboarding');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post(`/api/onboarding-invites/${req.params.id}/cancel`);
        if (data?.refundRequired) {
            setFlash(res, 'warning', 'Onboarding invite cancelled and bed released. Payment had already been received — flagged for manual refund.');
        } else {
            setFlash(res, 'info', 'Onboarding invite cancelled and bed released back to Free.');
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to cancel onboarding invite.'));
    }

    return res.redirect(back);
});

router.get('/stays/:stayId/id-proof', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const { data } = await api.get(`/api/files/id-proof/sign/${req.params.stayId}`);
        if (!data?.signedUrl) {
            return res.status(404).send('No private ID document on file.');
        }
        const fileRes = await api.get(data.signedUrl, { responseType: 'arraybuffer' });
        const contentType = fileRes.headers['content-type'] || 'application/octet-stream';
        res.setHeader('Content-Type', contentType);
        res.setHeader('Cache-Control', 'no-store');
        return res.send(Buffer.from(fileRes.data));
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        const status = err.response?.status || 500;
        return res.status(status).send(extractApiError(err, 'Unable to load private ID proof document.'));
    }
});

router.get('/payments/:paymentId/proof', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const { data } = await api.get(`/api/files/upi-proof/sign/${req.params.paymentId}`);
        if (!data?.signedUrl) {
            return res.status(404).send('No private payment proof on file.');
        }
        const fileRes = await api.get(data.signedUrl, { responseType: 'arraybuffer' });
        const contentType = fileRes.headers['content-type'] || 'application/octet-stream';
        res.setHeader('Content-Type', contentType);
        res.setHeader('Cache-Control', 'no-store');
        return res.send(Buffer.from(fileRes.data));
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        const status = err.response?.status || 500;
        return res.status(status).send(extractApiError(err, 'Unable to load private payment proof.'));
    }
});

// JSON Proxy endpoints for Screen 2: Floors, Units & Beds builder
async function forwardSetupJson(req, res, fn) {
    try {
        const result = await fn();
        if (result.status === 204) {
            return res.status(204).send();
        }
        return res.status(result.status || 200).json(result.data);
    } catch (err) {
        if (err.response?.status === 401) {
            return res.status(401).json({ message: 'Session expired. Please sign in again.' });
        }
        const status = err.response?.status || 500;
        const message = extractApiError(err, 'Operation failed.');
        return res.status(status).json({ message });
    }
}

router.get('/setup/properties/:propertyId/layout', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.get(`/api/properties/${req.params.propertyId}/layout`));
});

router.post('/setup/properties/:propertyId/floors', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.post(`/api/properties/${req.params.propertyId}/floors`, req.body));
});

router.put('/setup/floors/:floorId', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.put(`/api/floors/${req.params.floorId}`, req.body));
});

router.post('/setup/floors/:floorId/copy', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.post(`/api/floors/${req.params.floorId}/copy`, req.body));
});

router.delete('/setup/floors/:floorId', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.delete(`/api/floors/${req.params.floorId}`));
});

router.post('/setup/floors/:floorId/units', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.post(`/api/floors/${req.params.floorId}/units`, req.body));
});

router.post('/setup/floors/:floorId/units/bulk', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.post(`/api/floors/${req.params.floorId}/units/bulk`, req.body));
});

router.put('/setup/units/:unitId', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.put(`/api/units/${req.params.unitId}`, req.body));
});

router.post('/setup/units/:unitId/duplicate', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.post(`/api/units/${req.params.unitId}/duplicate`, req.body));
});

router.delete('/setup/units/:unitId', requireRole('SuperAdmin', 'PgOwner'), (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    return forwardSetupJson(req, res, () => api.delete(`/api/units/${req.params.unitId}`));
});

router.post('/invoices/:id/cashfree-order', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/payment-status?order_id={order_id}&invoice_id=${encodeURIComponent(req.params.id)}`;

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/cashfree-order`, { returnUrl });
        return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Cashfree Sandbox order.')
        });
    }
});

router.post('/guests/:id/resend-welcome', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}/guests/${req.params.id}`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post(`/api/notifications/whatsapp/resend-welcome/${req.params.id}`);
        if (data.success) {
            setFlash(
                res,
                'success',
                data.simulated
                    ? `WhatsApp welcome simulated for ${data.normalizedPhone} (${data.templateName}).`
                    : `WhatsApp welcome sent to ${data.normalizedPhone} (ID: ${data.externalId || 'sent'}).`
            );
        } else {
            setWhatsAppWarning(res, `WhatsApp delivery failed (${data.templateName}): ${data.errorMessage || 'check Meta logs.'}`);
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to resend WhatsApp welcome notification.'));
    }

    return res.redirect(back);
});

router.post('/properties/:propertyId/payment-settings/ac-rate', requireRole('SuperAdmin', 'PgOwner', 'PgManager'), async (req, res) => {
    const propertyId = Number(req.params.propertyId);
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=payment-rules&propertyId=${propertyId}`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const rate = Number(req.body.acElectricityRatePerUnit || 0);
        await api.patch(`/api/properties/${propertyId}/payment-settings/ac-rate`, {
            acElectricityRatePerUnit: Number.isFinite(rate) && rate >= 0 ? rate : 0
        });
        req.session.flash = { type: 'success', message: 'AC electricity rate updated.' };
    } catch (err) {
        req.session.flash = { type: 'error', message: getErrorMessage(err, 'Failed to update AC electricity rate.') };
    }
    return res.redirect(back);
});

router.post('/ac-meters/readings', requireRole('SuperAdmin', 'PgOwner', 'PgManager'), async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const propertyId = req.body.propertyId ? Number(req.body.propertyId) : null;
    const defaultBack = propertyId ? `${basePath}?tab=ac-meters&propertyId=${propertyId}` : `${basePath}?tab=ac-meters`;
    const back = safeRedirectPath(req, defaultBack);
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post('/api/ac-meters/readings', {
            roomId: Number(req.body.roomId),
            readingDate: req.body.readingDate,
            currentReading: Number(req.body.currentReading),
            readingType: req.body.readingType || 'MonthlyBilling'
        });
        req.session.flash = {
            type: 'success',
            message: `Saved AC meter reading for ${data.roomNumber}: ${data.consumedUnits} units (INR ${Number(data.totalBillAmount || 0).toFixed(2)}).`
        };
    } catch (err) {
        req.session.flash = { type: 'error', message: getErrorMessage(err, 'Failed to save AC meter reading.') };
    }
    return res.redirect(back);
});

router.get('/properties/:propertyId/payment-settings', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const { data } = await api.get(`/api/properties/${req.params.propertyId}/payment-settings`);
        return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Failed to load property payment settings.')
        });
    }
});

router.post('/properties/:propertyId/payment-settings', requireRole('SuperAdmin', 'PgOwner'), async (req, res) => {
    const propertyId = Number(req.params.propertyId);
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=payment-rules&propertyId=${propertyId}`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const { API_BASE_URL } = require('../services/apiClient');

    try {
        const payload = {
            depositRefundPolicy: req.body.depositRefundPolicy || 'Refundable',
            depositPolicyNote: req.body.depositPolicyNote || null,
            enableCashfree: req.body.enableCashfree === 'true' || req.body.enableCashfree === true,
            enableDirectUpi: req.body.enableDirectUpi === 'true' || req.body.enableDirectUpi === true,
            enableCash: req.body.enableCash === 'true' || req.body.enableCash === true,
            upiId: req.body.upiId || null,
            upiMobileNumber: req.body.upiMobileNumber || null,
            bankAccountHolderName: req.body.bankAccountHolderName || null,
            houseRules: req.body.houseRules !== undefined ? req.body.houseRules : null,
            gstin: req.body.gstin !== undefined ? req.body.gstin : null,
            cashfreeAppId: req.body.cashfreeAppId !== undefined ? req.body.cashfreeAppId : null,
            cashfreeSecretKey: req.body.cashfreeSecretKey || null,
            cashfreeWebhookSecret: req.body.cashfreeWebhookSecret || null,
            razorpayKeyId: req.body.razorpayKeyId !== undefined ? req.body.razorpayKeyId : null,
            razorpayKeySecret: req.body.razorpayKeySecret || null,
            razorpayWebhookSecret: req.body.razorpayWebhookSecret || null,
            acElectricityRatePerUnit: req.body.acElectricityRatePerUnit !== undefined && req.body.acElectricityRatePerUnit !== ''
                ? Number(req.body.acElectricityRatePerUnit)
                : null
        };

        await api.put(`/api/properties/${propertyId}/payment-settings`, payload);

        if (req.body.qrFileBase64 && String(req.body.qrFileBase64).trim()) {
            const mime = (req.body.qrContentType || 'image/png').trim();
            const fileName = (req.body.qrFileName || 'upi-qr.png').trim();
            const buffer = Buffer.from(String(req.body.qrFileBase64).trim(), 'base64');

            const headers = {};
            if (req.authToken) headers['Authorization'] = `Bearer ${req.authToken}`;
            if (req.selectedOwnerId) headers['X-Owner-Id'] = String(req.selectedOwnerId);

            const scope = String(req.body.qrApplyScope || 'current').trim();
            let targetIds = [propertyId];
            if (scope === 'all') {
                const { data: propsList } = await api.get('/api/properties');
                const ids = Array.isArray(propsList) ? propsList.map((p) => Number(p.id)).filter((id) => id > 0) : [];
                if (ids.length > 0) targetIds = ids;
            } else if (scope === 'selected') {
                const rawSelected = req.body.qrTargetPropertyIds;
                const arr = Array.isArray(rawSelected) ? rawSelected : (rawSelected ? [rawSelected] : []);
                const ids = arr.map(Number).filter((id) => Number.isInteger(id) && id > 0);
                if (ids.length > 0) targetIds = ids;
            }

            for (const targetPid of targetIds) {
                const form = new FormData();
                form.append('file', new Blob([buffer], { type: mime }), fileName);
                const qrResp = await fetch(`${API_BASE_URL}/api/properties/${targetPid}/payment-settings/qr`, {
                    method: 'POST',
                    headers,
                    body: form
                });
                if (!qrResp.ok) {
                    const errJson = await qrResp.json().catch(() => ({}));
                    throw new Error(errJson.message || `Settings saved, but QR code upload failed for property #${targetPid}.`);
                }
            }
        }

        setFlash(res, 'success', 'Rules & Payment Settings saved successfully.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, err.message || 'Failed to save payment settings.'));
    }

    return res.redirect(back);
});

router.post('/payments/:id/verify-screenshot', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=payments`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const { data } = await api.post(`/api/payments/${req.params.id}/verify-screenshot`, {
            utrReference: req.body.utrReference || null,
            sourceType: req.body.sourceType || null
        });
        setFlash(
            res,
            'success',
            data.receiptPdfUrl
                ? `Payment verified & marked Paid! Emerald PDF receipt sent.`
                : 'Payment verified & marked Paid!'
        );
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to verify payment screenshot.'));
    }

    return res.redirect(back);
});

router.post('/payments/:id/reject-screenshot', async (req, res) => {
    const basePath = getDashboardPathForRole(req.user?.role);
    const back = safeRedirectPath(req, `${basePath}?tab=payments`);
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/payments/${req.params.id}/reject-screenshot`, {
            reason: req.body.reason || null,
            sourceType: req.body.sourceType || null
        });
        setFlash(res, 'warning', 'Screenshot rejected. Guest has been asked to share a clearer screenshot.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to reject screenshot.'));
    }

    return res.redirect(back);
});

module.exports = router;
