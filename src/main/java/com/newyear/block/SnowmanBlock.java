package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.DyeColor;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.BaseEntityBlock;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BooleanProperty;
import net.minecraft.world.level.block.state.properties.IntegerProperty;
import net.minecraft.world.phys.BlockHitResult;

/** An interactive snowman with a pumpkin hat, carrot nose, twig arms and a wool scarf. */
public final class SnowmanBlock extends Block {
    public static final BooleanProperty HAT = BooleanProperty.create("hat");
    public static final BooleanProperty NOSE = BooleanProperty.create("nose");
    public static final BooleanProperty ARMS = BooleanProperty.create("arms");
    public static final BooleanProperty SCARF = BooleanProperty.create("scarf");
    public static final IntegerProperty SCARF_COLOR = IntegerProperty.create("scarf_color", 0, 15);

    public SnowmanBlock(Properties properties) {
        super(properties.noOcclusion().strength(0.3F).sound(SoundType.SNOW));
        registerDefaultState(defaultBlockState()
                .setValue(HAT, false)
                .setValue(NOSE, false)
                .setValue(ARMS, false)
                .setValue(SCARF, false)
                .setValue(SCARF_COLOR, 14));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(HAT, NOSE, ARMS, SCARF, SCARF_COLOR);
    }

    @Override
    protected InteractionResult useItemOn(ItemStack stack, BlockState state, Level level, BlockPos pos,
                                          Player player, InteractionHand hand, BlockHitResult hit) {
        if (level.isClientSide()) return InteractionResult.SUCCESS;

        BlockState updated = null;
        ItemStack accessory = stack;

        if (stack.is(Items.CARVED_PUMPKIN) && !state.getValue(HAT)) {
            updated = state.setValue(HAT, true);
        } else if (stack.is(Items.CARROT) && !state.getValue(NOSE)) {
            updated = state.setValue(NOSE, true);
        } else if (stack.is(Items.STICK) && !state.getValue(ARMS)) {
            updated = state.setValue(ARMS, true);
        } else {
            int color = woolColor(stack);
            if (color >= 0 && !state.getValue(SCARF)) {
                updated = state.setValue(SCARF, true).setValue(SCARF_COLOR, color);
            }
        }

        if (updated == null) return InteractionResult.PASS;
        level.setBlock(pos, updated, 3);
        if (!player.getAbilities().instabuild) accessory.shrink(1);
        level.playSound(null, pos, SoundEvents.SNOW_PLACE, SoundSource.BLOCKS, 0.8F, 1.0F);
        snowParticles(level, pos);
        return InteractionResult.SUCCESS;
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (level.isClientSide()) return InteractionResult.SUCCESS;

        if (player.isShiftKeyDown()) {
            if (state.getValue(HAT)) {
                level.setBlock(pos, state.setValue(HAT, false), 3);
                giveOrDrop(player, level, pos, new ItemStack(Items.CARVED_PUMPKIN));
            } else if (state.getValue(NOSE)) {
                level.setBlock(pos, state.setValue(NOSE, false), 3);
                giveOrDrop(player, level, pos, new ItemStack(Items.CARROT));
            } else if (state.getValue(ARMS)) {
                level.setBlock(pos, state.setValue(ARMS, false), 3);
                giveOrDrop(player, level, pos, new ItemStack(Items.STICK, 2));
            } else if (state.getValue(SCARF)) {
                int color = state.getValue(SCARF_COLOR);
                level.setBlock(pos, state.setValue(SCARF, false), 3);
                giveOrDrop(player, level, pos, new ItemStack(woolForColor(color)));
            } else {
                snowParticles(level, pos);
            }
            level.playSound(null, pos, SoundEvents.SNOW_BREAK, SoundSource.BLOCKS, 0.75F, 1.1F);
            return InteractionResult.SUCCESS;
        }

        snowParticles(level, pos);
        level.playSound(null, pos, SoundEvents.SNOW_PLACE, SoundSource.BLOCKS, 0.45F, 1.4F);
        return InteractionResult.SUCCESS;
    }

    private static int woolColor(ItemStack stack) {
        var id = net.minecraft.core.registries.BuiltInRegistries.ITEM.getKey(stack.getItem());
        if (id == null || !id.getNamespace().equals("minecraft") || !id.getPath().endsWith("_wool")) {
            return -1;
        }
        String name = id.getPath().substring(0, id.getPath().length() - "_wool".length());
        DyeColor color = switch (name) {
            case "white" -> DyeColor.WHITE;
            case "orange" -> DyeColor.ORANGE;
            case "magenta" -> DyeColor.MAGENTA;
            case "light_blue" -> DyeColor.LIGHT_BLUE;
            case "yellow" -> DyeColor.YELLOW;
            case "lime" -> DyeColor.LIME;
            case "pink" -> DyeColor.PINK;
            case "gray" -> DyeColor.GRAY;
            case "light_gray" -> DyeColor.LIGHT_GRAY;
            case "cyan" -> DyeColor.CYAN;
            case "purple" -> DyeColor.PURPLE;
            case "blue" -> DyeColor.BLUE;
            case "brown" -> DyeColor.BROWN;
            case "green" -> DyeColor.GREEN;
            case "red" -> DyeColor.RED;
            case "black" -> DyeColor.BLACK;
            default -> null;
        };
        return color == null ? -1 : color.getId();
    }

    private static net.minecraft.world.item.Item woolForColor(int id) {
        return switch (DyeColor.byId(id)) {
            case WHITE -> net.minecraft.world.level.block.Blocks.WHITE_WOOL.asItem();
            case ORANGE -> net.minecraft.world.level.block.Blocks.ORANGE_WOOL.asItem();
            case MAGENTA -> net.minecraft.world.level.block.Blocks.MAGENTA_WOOL.asItem();
            case LIGHT_BLUE -> net.minecraft.world.level.block.Blocks.LIGHT_BLUE_WOOL.asItem();
            case YELLOW -> net.minecraft.world.level.block.Blocks.YELLOW_WOOL.asItem();
            case LIME -> net.minecraft.world.level.block.Blocks.LIME_WOOL.asItem();
            case PINK -> net.minecraft.world.level.block.Blocks.PINK_WOOL.asItem();
            case GRAY -> net.minecraft.world.level.block.Blocks.GRAY_WOOL.asItem();
            case LIGHT_GRAY -> net.minecraft.world.level.block.Blocks.LIGHT_GRAY_WOOL.asItem();
            case CYAN -> net.minecraft.world.level.block.Blocks.CYAN_WOOL.asItem();
            case PURPLE -> net.minecraft.world.level.block.Blocks.PURPLE_WOOL.asItem();
            case BLUE -> net.minecraft.world.level.block.Blocks.BLUE_WOOL.asItem();
            case BROWN -> net.minecraft.world.level.block.Blocks.BROWN_WOOL.asItem();
            case GREEN -> net.minecraft.world.level.block.Blocks.GREEN_WOOL.asItem();
            case RED -> net.minecraft.world.level.block.Blocks.RED_WOOL.asItem();
            case BLACK -> net.minecraft.world.level.block.Blocks.BLACK_WOOL.asItem();
        };
    }

    private static void giveOrDrop(Player player, Level level, BlockPos pos, ItemStack stack) {
        if (!player.getInventory().add(stack)) Block.popResource(level, pos, stack);
    }

    private static void snowParticles(Level level, BlockPos pos) {
        if (level instanceof ServerLevel serverLevel) {
            serverLevel.sendParticles(ParticleTypes.SNOWFLAKE,
                    pos.getX() + 0.5, pos.getY() + 1.0, pos.getZ() + 0.5,
                    12, 0.22, 0.24, 0.22, 0.015);
        }
    }
}
