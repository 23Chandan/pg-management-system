const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash, setPaymentConfirmation } = require('../middleware/flash');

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
            securityDeposit: Number(req.body.securityDeposit),
            bedLabels: bedLabels && bedLabels.length > 0 ? bedLabels : null,
            bedCount: bedLabels && bedLabels.length > 0 ? null : Number(req.body.bedCount || 1)
        });
        setFlash(res, 'success', `Room ${req.body.roomNumber} created successfully.`);
    } catch (err) {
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
        setFlash(res, 'danger', extractApiError(err, 'Failed to update bed status.'));
    }

    return res.redirect(back);
});

router.post('/bookings', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${req.protocol}://${req.get('host')}/payments/cashfree-link/return?link_id={link_id}`;
    const paymentMode = req.body.paymentMode === 'Online' ? 'Online' : 'Cash';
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
        setFlash(res, 'danger', extractApiError(err, 'Failed to check in booking.'));
    }

    return res.redirect(back);
});

router.post('/guests/register', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${req.protocol}://${req.get('host')}/payments/cashfree-link/return?link_id={link_id}`;
    const paymentMode = req.body.paymentMode === 'Online' ? 'Online' : 'Cash';
    const cashReceived = req.body.cashReceived === 'on' || req.body.cashReceived === 'true';

    try {
        const { data } = await api.post('/api/users', {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password,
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
            setFlash(res, 'success', `Guest account created for ${req.body.fullName}! Copy or open the Cashfree Sandbox Payment Link below.`);
        } else {
            setFlash(res, 'success', `Guest account created for ${req.body.fullName}.`);
        }
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to register guest account.'));
    }

    return res.redirect(back);
});

router.post('/guests/check-in', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    const returnUrl = `${req.protocol}://${req.get('host')}/payments/cashfree-link/return?link_id={link_id}`;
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
    } catch (err) {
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
            setFlash(
                res,
                'success',
                `Cashfree payment verified as Paid (${data.payment.transactionId || data.payment.cashfreeLinkId}).`
            );
        } else {
            setFlash(
                res,
                'warning',
                `Cashfree payment link status is ${data.cashfreeLinkStatus || 'ACTIVE'} (still Pending).`
            );
        }
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to verify Cashfree payment link status.'));
    }

    return res.redirect(back);
});

router.post('/onboarding-payments/:id/mark-cash-paid', async (req, res) => {
    const back = safeRedirectPath(req, '/manager?tab=payments');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/onboarding-payments/${req.params.id}/mark-cash-paid`, {
            transactionId: req.body.transactionId || null
        });
        setFlash(res, 'success', 'Cash payment marked as Paid.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to mark cash payment as paid.'));
    }

    return res.redirect(back);
});

router.post('/stays/:stayId/check-out', async (req, res) => {
    const back = safeRedirectPath(req, '/manager');
    const api = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        await api.post(`/api/guests/stays/${req.params.stayId}/check-out`, {
            checkOutDate: req.body.checkOutDate || null,
            markBedMaintenance: req.body.markBedMaintenance === 'on' || req.body.markBedMaintenance === 'true'
        });
        setFlash(res, 'success', 'Guest checked out and bed status updated.');
    } catch (err) {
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
        setFlash(
            res,
            'success',
            `Late fee run (${data.asOfDate}): updated ${data.updatedInvoicesCount} invoice(s), added INR ${data.totalLateFeesAdded}.`
        );
    } catch (err) {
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
        setFlash(res, 'danger', extractApiError(err, 'Failed to record manual payment.'));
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
        setFlash(res, 'danger', extractApiError(err, 'Failed to run daily notification jobs.'));
    }

    return res.redirect(back);
});

module.exports = router;
