-- =============================================================================
--  Ubicaciones de mercancía (put-away) y localización por referencia.
--
--  locations        : huecos físicos del almacén (código único, zona opcional).
--  stock_placements : mercancía ubicada en un hueco (referencia + cantidad).
--
--  Flujo "módulo libre": se escanea/teclea una referencia + un hueco + cantidad.
--  El hueco se crea al vuelo si no existe. La búsqueda es libre sobre
--  product_code + barcode + description.
-- =============================================================================

create table if not exists locations (
    id          uuid primary key,
    code        text        not null,
    zone        text,
    description text,
    active      boolean     not null default true,
    created_at  timestamptz not null default now(),
    unique (code)
);

create table if not exists stock_placements (
    id           uuid primary key,
    location_id  uuid          not null references locations(id) on delete cascade,
    product_code text,
    barcode      text,
    description  text          not null default '',
    quantity     numeric(14,3) not null default 0,
    unit         text,
    created_at   timestamptz   not null default now(),
    updated_at   timestamptz   not null default now()
);

create index if not exists ix_stock_placements_location on stock_placements(location_id);

-- Búsqueda por referencia (case-insensitive). Índices sobre expresiones en minúscula.
create index if not exists ix_stock_placements_product_code on stock_placements(lower(product_code));
create index if not exists ix_stock_placements_barcode      on stock_placements(lower(barcode));
create index if not exists ix_stock_placements_description  on stock_placements(lower(description));

-- Una referencia aparece una sola vez por hueco: (hueco + product_code + barcode).
-- Permite acumular cantidad al re-ubicar la misma referencia en el mismo hueco.
create unique index if not exists ux_stock_placements_slot
    on stock_placements(location_id, lower(coalesce(product_code, '')), lower(coalesce(barcode, '')));
