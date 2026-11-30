-- =============================================================================
--  Gestión de Almacén — SOLO creación de tablas (DDL).
--
--  Crea únicamente las tablas e índices del almacén. NO crea rol ni base de
--  datos, y NO carga datos de ejemplo. Lánzalo contra una base de datos que
--  ya exista y conectado con un usuario con permisos.
--
--  Es IDEMPOTENTE (create table if not exists / create index if not exists).
--
--  USO:
--    psql -h localhost -p 5433 -U warehouse -d warehouse -f db/schema.sql
--    (o dentro del contenedor)
--    docker exec -i warehouse-db psql -U warehouse -d warehouse < db/schema.sql
--
--  Es el mismo esquema que src/Warehouse.Api/Migrations/001_init.sql (el que
--  aplica el migrador de la API al arrancar). Para crear ADEMÁS el rol, la BD
--  y los datos de prueba en un solo paso, usa db/create-database-standalone.sql.
-- =============================================================================

create table if not exists load_orders (
    id           uuid primary key,
    external_ref text        not null,
    customer     text,
    order_date   date,
    notes        text,
    created_at   timestamptz not null default now(),
    unique (external_ref)
);

create table if not exists load_order_lines (
    id            uuid primary key,
    load_order_id uuid          not null references load_orders(id) on delete cascade,
    external_ref  text,
    product_code  text,
    barcode       text,
    description   text          not null default '',
    quantity      numeric(14,3) not null default 0,
    unit          text
);
create index if not exists ix_load_order_lines_order on load_order_lines(load_order_id);
create index if not exists ix_load_order_lines_barcode on load_order_lines(barcode);

-- Flujo 1: verificación de recepción --------------------------------------
create table if not exists verification_sessions (
    id                   uuid primary key,
    load_order_id        uuid        not null references load_orders(id),
    status               int         not null default 0,
    final_observation    text,
    supervisor_name      text,
    supervisor_signature text,
    carrier_name         text,
    carrier_signature    text,
    created_at           timestamptz not null default now(),
    completed_at         timestamptz
);
create index if not exists ix_verification_sessions_order on verification_sessions(load_order_id);

create table if not exists verification_lines (
    id                      uuid primary key,
    verification_session_id uuid          not null references verification_sessions(id) on delete cascade,
    load_order_line_id      uuid          not null references load_order_lines(id),
    result                  int           not null default 0,
    observation             text,
    product_code            text,
    barcode                 text,
    description             text          not null default '',
    quantity                numeric(14,3) not null default 0,
    unit                    text
);
create index if not exists ix_verification_lines_session on verification_lines(verification_session_id);

-- Flujo 2: preparación de pedido -------------------------------------------
create table if not exists picking_sessions (
    id                 uuid primary key,
    load_order_id      uuid        not null references load_orders(id),
    status             int         not null default 0,
    observation        text,
    preparer_name      text,
    preparer_signature text,
    created_at         timestamptz not null default now(),
    completed_at       timestamptz
);
create index if not exists ix_picking_sessions_order on picking_sessions(load_order_id);

create table if not exists picking_lines (
    id                 uuid primary key,
    picking_session_id uuid          not null references picking_sessions(id) on delete cascade,
    load_order_line_id uuid          not null references load_order_lines(id),
    barcode            text,
    required_quantity  numeric(14,3) not null default 0,
    loaded_quantity    numeric(14,3) not null default 0,
    status             int           not null default 0,
    observation        text,
    product_code       text,
    description        text          not null default '',
    unit               text
);
create index if not exists ix_picking_lines_session on picking_lines(picking_session_id);

-- Ubicaciones: put-away y localización por referencia ----------------------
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
create index if not exists ix_stock_placements_product_code on stock_placements(lower(product_code));
create index if not exists ix_stock_placements_barcode on stock_placements(lower(barcode));
create index if not exists ix_stock_placements_description on stock_placements(lower(description));
create unique index if not exists ux_stock_placements_slot
    on stock_placements(location_id, lower(coalesce(product_code, '')), lower(coalesce(barcode, '')));
