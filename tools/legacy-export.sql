-- Exporta os dados de UM usuário do Postgres do sistema antigo em JSON, para o comando import-legacy.
-- Inclui as categorias/subcategorias padrão do sistema (sem dono) e as do usuário.
-- Uso (no servidor):
--   docker exec -i contabilidade-postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -t -A -v uid=1' \
--     < legacy-export.sql > legacy.json
SELECT json_build_object(
  'user', (SELECT row_to_json(u) FROM (SELECT id, email, nome FROM usuarios WHERE id = :uid) u),
  'cards', (SELECT COALESCE(json_agg(c ORDER BY c.id), '[]'::json)
            FROM (SELECT id, nome, limite, dia_fatura, dia_vencimento FROM cartoes WHERE userid = :uid) c),
  'categories', (SELECT COALESCE(json_agg(c ORDER BY c.id), '[]'::json)
            FROM (SELECT id, nome, icone, cor, tipo, userid FROM categoria
                  WHERE userid IS NULL OR userid = :uid) c),
  'subcategories', (SELECT COALESCE(json_agg(s ORDER BY s.id), '[]'::json)
            FROM (SELECT id, idcategoria, nome, icone, cor, userid FROM subcategoria
                  WHERE userid IS NULL OR userid = :uid) s),
  'budgets', (SELECT COALESCE(json_agg(p ORDER BY p.id), '[]'::json)
            FROM (SELECT id, categoriaid, subcategoriaid, valor, tipo, data
                  FROM planejamento WHERE userid = :uid) p),
  'goals', (SELECT COALESCE(json_agg(o ORDER BY o.id), '[]'::json)
            FROM (SELECT id, nome, tipo, valor_objetivo, valor_mensal, valor_acumulado, data_final
                  FROM objetivos WHERE usuario_id = :uid) o),
  'loans', (SELECT COALESCE(json_agg(row_to_json(l) ORDER BY l.contracted_at), '[]'::json)
            FROM (SELECT ln.id, ln.institution_name, ln.principal_amount, ln.monthly_interest_rate, ln.status,
                         to_char(ln.contracted_at, 'YYYY-MM-DD') AS contracted_at,
                         (SELECT COALESCE(json_agg(json_build_object(
                                 'id', i.id, 'installment_number', i.installment_number,
                                 'due_date', to_char(i.due_date, 'YYYY-MM-DD'), 'original_amount', i.original_amount,
                                 'principal_component', i.principal_component, 'interest_component', i.interest_component,
                                 'status', i.status) ORDER BY i.installment_number), '[]'::json)
                            FROM loan_installments i WHERE i.loan_id = ln.id) AS installments,
                         (SELECT COALESCE(json_agg(json_build_object(
                                 'installment_id', p.installment_id, 'payment_date', to_char(p.payment_date, 'YYYY-MM-DD'),
                                 'amount_paid', p.amount_paid, 'discount_amount', p.discount_amount,
                                 'penalty_interest', p.penalty_interest, 'payment_method', p.payment_method)
                                 ORDER BY p.payment_date), '[]'::json)
                            FROM loan_payments p WHERE p.loan_id = ln.id) AS payments
                  FROM loans ln
                  -- O app antigo guardava o usuário como UUID derivado do id numérico (000...0001 para o id 1).
                  WHERE ln.user_id::text = '00000000-0000-0000-0000-' || lpad(:uid::text, 12, '0')) l),
  'planned', (SELECT COALESCE(json_agg(pl ORDER BY pl.data_prevista, pl.id), '[]'::json)
            FROM (SELECT id, descricao, tipo, valor, data_prevista, idcategoria, recorrencia, data_limite_recorrencia,
                         status, parent_recurrence_id
                  FROM planned_transactions WHERE userid = :uid) pl),
  'transactions', (SELECT COALESCE(json_agg(t ORDER BY t.id), '[]'::json)
            FROM (SELECT id, tipo, descricao, valor, data, status, cartaoid, pagamento,
                         parcela_grupo_id, parcela_numero, parcela_total, idcategoria, idsubcategoria
                  FROM transacoes WHERE userid = :uid) t)
);
