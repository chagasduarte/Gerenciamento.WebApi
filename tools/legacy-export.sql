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
  'transactions', (SELECT COALESCE(json_agg(t ORDER BY t.id), '[]'::json)
            FROM (SELECT id, tipo, descricao, valor, data, status, cartaoid, pagamento,
                         parcela_grupo_id, parcela_numero, parcela_total, idcategoria, idsubcategoria
                  FROM transacoes WHERE userid = :uid) t)
);
