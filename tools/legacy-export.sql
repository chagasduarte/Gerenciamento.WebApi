-- Exporta os dados de UM usuário do Postgres do sistema antigo em JSON, para o comando import-legacy.
-- Uso (no servidor):
--   docker exec contabilidade-postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -t -A -v uid=1 -f -' \
--     < legacy-export.sql > legacy.json
SELECT json_build_object(
  'user', (SELECT row_to_json(u) FROM (SELECT id, email, nome FROM usuarios WHERE id = :uid) u),
  'cards', (SELECT COALESCE(json_agg(c ORDER BY c.id), '[]'::json)
            FROM (SELECT id, nome, limite, dia_fatura, dia_vencimento FROM cartoes WHERE userid = :uid) c),
  'transactions', (SELECT COALESCE(json_agg(t ORDER BY t.id), '[]'::json)
            FROM (SELECT id, tipo, descricao, valor, data, status, cartaoid, pagamento,
                         parcela_grupo_id, parcela_numero, parcela_total
                  FROM transacoes WHERE userid = :uid) t)
);
