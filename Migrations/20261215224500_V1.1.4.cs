using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tailgrab.Migrations
{
    /// <inheritdoc />
    public partial class V114 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "WatchEnabled",
                table: "AvatarInfo",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "WatchSource",
                table: "AvatarInfo",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "WatchNotes",
                table: "AvatarInfo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WatchLastSeenInFeedAt",
                table: "AvatarInfo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WatchRemovedAt",
                table: "AvatarInfo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WatchRemovedBy",
                table: "AvatarInfo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AvatarInfo_WatchEnabled",
                table: "AvatarInfo",
                column: "WatchEnabled");

            migrationBuilder.CreateIndex(
                name: "IX_AvatarInfo_WatchSource",
                table: "AvatarInfo",
                column: "WatchSource");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AvatarInfo_WatchEnabled",
                table: "AvatarInfo");

            migrationBuilder.DropIndex(
                name: "IX_AvatarInfo_WatchSource",
                table: "AvatarInfo");

            migrationBuilder.DropColumn(
                name: "WatchEnabled",
                table: "AvatarInfo");

            migrationBuilder.DropColumn(
                name: "WatchLastSeenInFeedAt",
                table: "AvatarInfo");

            migrationBuilder.DropColumn(
                name: "WatchNotes",
                table: "AvatarInfo");

            migrationBuilder.DropColumn(
                name: "WatchRemovedAt",
                table: "AvatarInfo");

            migrationBuilder.DropColumn(
                name: "WatchRemovedBy",
                table: "AvatarInfo");

            migrationBuilder.DropColumn(
                name: "WatchSource",
                table: "AvatarInfo");
        }
    }
}
