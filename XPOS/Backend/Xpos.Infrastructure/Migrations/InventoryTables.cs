using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Xpos.Infrastructure.Migrations;

[DbContext(typeof(PosDatabase))]
[Migration("20261126000200_InventoryTables")]
public sealed class InventoryTables : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE inventory_catalog (id INTEGER PRIMARY KEY CHECK(id=1), revision INTEGER NOT NULL);
        CREATE TABLE product_categories (name TEXT PRIMARY KEY, position INTEGER NULL);
        CREATE TABLE product_units (name TEXT PRIMARY KEY);
        CREATE TABLE products (
            id TEXT PRIMARY KEY, position INTEGER NOT NULL, name TEXT NOT NULL, sku TEXT NOT NULL, sku_key TEXT NULL UNIQUE,
            category TEXT NOT NULL REFERENCES product_categories(name), unit TEXT NOT NULL REFERENCES product_units(name),
            cost TEXT NOT NULL, price TEXT NOT NULL, stock TEXT NOT NULL, active INTEGER NOT NULL CHECK(active IN (0,1)),
            photo INTEGER NOT NULL, image_path TEXT NULL, track_inventory INTEGER NOT NULL CHECK(track_inventory IN (0,1)), minimum_stock INTEGER NOT NULL CHECK(minimum_stock>=0));
        CREATE INDEX ix_products_category ON products(category);
        CREATE INDEX ix_products_active ON products(active);
        CREATE TABLE product_barcodes (product_id TEXT NOT NULL REFERENCES products(id), kind INTEGER NOT NULL CHECK(kind IN (0,1)), code TEXT NOT NULL, code_key TEXT NOT NULL, PRIMARY KEY(product_id,kind));
        CREATE INDEX ix_product_barcodes_code ON product_barcodes(code_key);
        CREATE TRIGGER barcode_unique_insert BEFORE INSERT ON product_barcodes WHEN EXISTS (SELECT 1 FROM product_barcodes WHERE code_key=NEW.code_key AND product_id<>NEW.product_id)
        BEGIN SELECT RAISE(ABORT,'Barcode belongs to another product'); END;
        CREATE TRIGGER barcode_unique_update BEFORE UPDATE ON product_barcodes WHEN EXISTS (SELECT 1 FROM product_barcodes WHERE code_key=NEW.code_key AND product_id<>NEW.product_id)
        BEGIN SELECT RAISE(ABORT,'Barcode belongs to another product'); END;
        CREATE TABLE stock_movements (id TEXT PRIMARY KEY, position INTEGER NOT NULL UNIQUE, product_id TEXT NOT NULL REFERENCES products(id), at TEXT NOT NULL, operation TEXT NOT NULL,
            quantity_change TEXT NOT NULL, previous_stock TEXT NOT NULL, new_stock TEXT NOT NULL, reason TEXT NOT NULL, reference TEXT NOT NULL, actor TEXT NOT NULL, operation_id TEXT NOT NULL);
        CREATE INDEX ix_stock_movements_product ON stock_movements(product_id,position);
        CREATE INDEX ix_stock_movements_operation ON stock_movements(operation_id);
        CREATE TRIGGER stock_movements_no_update BEFORE UPDATE ON stock_movements BEGIN SELECT RAISE(ABORT,'Stock history is append-only'); END;
        CREATE TRIGGER stock_movements_no_delete BEFORE DELETE ON stock_movements BEGIN SELECT RAISE(ABORT,'Stock history is append-only'); END;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Restore the pre-Phase-4 backup instead of downgrading inventory tables.");
    // These tables use parameterized SQL under the same EF transaction; they are not EF tracked entities.
    protected override void BuildTargetModel(ModelBuilder model) { model.HasAnnotation("ProductVersion", "10.0.0"); PosDatabase.Configure(model); }
}
