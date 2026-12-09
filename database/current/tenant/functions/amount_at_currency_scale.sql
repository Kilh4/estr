CREATE OR REPLACE FUNCTION tenant.amount_at_currency_scale(amount numeric, currency character)
 RETURNS boolean
 LANGUAGE sql
 IMMUTABLE PARALLEL SAFE
RETURN ((amount IS NULL) OR COALESCE((amount = round(amount, tenant.currency_scale(currency))), false))
